using System;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    internal static class ChallengeCircleWire
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct ChallengeCircleWireBits
        {
            [FieldOffset(0)] public float Single;
            [FieldOffset(0)] public uint Word;
        }

        internal const byte Message = 0xEE;
        internal const byte Tell = 1;
        internal const byte Links = 2;
        internal const int HeaderSize = 28;
        internal const int TellSize = 56;
        internal const int LinkRecordSize = 4;

        internal sealed class Packet
        {
            internal byte Kind;
            internal int Room;
            internal uint Generation;
            internal uint Wave;
            internal ushort CatalogId;
            internal float X;
            internal float Y;
            internal float Z;
            internal float RotationX;
            internal float RotationY;
            internal float RotationZ;
            internal float RotationW;
            internal bool TellActive;
            internal uint[] ProjectileIds;
        }

        internal sealed class LinkWave
        {
            internal int Room;
            internal uint Generation;
            internal uint Wave;
            internal ushort CatalogId;
            internal uint[] ProjectileIds;
        }

        internal static byte[] WriteTell(byte revision, int room, uint generation, uint wave, ushort catalogId,
            float x, float y, float z, float rotationX, float rotationY, float rotationZ, float rotationW,
            bool active)
        {
            byte[] packet = new byte[TellSize];
            WriteHeader(packet, Tell, revision, room, generation, wave, catalogId, 0);
            packet[6] = active ? (byte)1 : (byte)0;
            WriteSingle(packet, 28, x);
            WriteSingle(packet, 32, y);
            WriteSingle(packet, 36, z);
            WriteSingle(packet, 40, rotationX);
            WriteSingle(packet, 44, rotationY);
            WriteSingle(packet, 48, rotationZ);
            WriteSingle(packet, 52, rotationW);
            return packet;
        }

        internal static byte[] WriteLinks(byte revision, LinkWave wave)
        {
            int total = wave.ProjectileIds.Length;
            byte[] packet = new byte[HeaderSize + total * LinkRecordSize];
            if (packet.Length > WireProtocol.MaxInnerPayload) return null;
            WriteHeader(packet, Links, revision, wave.Room, wave.Generation, wave.Wave,
                wave.CatalogId, total);
            for (int index = 0; index < total; index++)
                WriteUInt32(packet, HeaderSize + index * LinkRecordSize, wave.ProjectileIds[index]);
            return packet;
        }

        internal static bool TryRead(byte[] packet, byte revision, out Packet parsed)
        {
            parsed = null;
            if (packet == null || packet.Length < HeaderSize || packet.Length > WireProtocol.MaxInnerPayload
                || BitConverter.ToUInt32(packet, 0) != WireProtocol.Magic || packet[4] != Message
                || packet[7] != revision || BitConverter.ToUInt16(packet, 26) != 0)
                return false;
            int room = BitConverter.ToInt32(packet, 8);
            uint generation = BitConverter.ToUInt32(packet, 12);
            uint wave = BitConverter.ToUInt32(packet, 16);
            ushort catalogId = BitConverter.ToUInt16(packet, 20);
            int total = BitConverter.ToUInt16(packet, 22);
            Packet result = new Packet
            {
                Kind = packet[5],
                Room = room,
                Generation = generation,
                Wave = wave,
                CatalogId = catalogId
            };
            if (packet[5] == Tell)
            {
                if (packet.Length != TellSize || packet[6] > 1 || total != 0
                    || packet[24] != 0 || packet[25] != 1) return false;
                result.X = BitConverter.ToSingle(packet, 28);
                result.Y = BitConverter.ToSingle(packet, 32);
                result.Z = BitConverter.ToSingle(packet, 36);
                result.RotationX = BitConverter.ToSingle(packet, 40);
                result.RotationY = BitConverter.ToSingle(packet, 44);
                result.RotationZ = BitConverter.ToSingle(packet, 48);
                result.RotationW = BitConverter.ToSingle(packet, 52);
                result.TellActive = packet[6] != 0;
                if (!IsFinite(result.X) || !IsFinite(result.Y) || !IsFinite(result.Z)
                    || !IsFinite(result.RotationX) || !IsFinite(result.RotationY)
                    || !IsFinite(result.RotationZ) || !IsFinite(result.RotationW)) return false;
                parsed = result;
                return true;
            }
            if (packet[5] != Links || packet[6] != 0 || total < 1
                || packet[24] != 0 || packet[25] != 1
                || packet.Length != HeaderSize + total * LinkRecordSize) return false;
            uint[] ids = new uint[total];
            for (int index = 0; index < total; index++)
                ids[index] = BitConverter.ToUInt32(packet, HeaderSize + index * LinkRecordSize);
            result.ProjectileIds = ids;
            parsed = result;
            return true;
        }

        internal static bool IsShapeValid(byte[] packet, byte revision)
        {
            return IsShapeValidSlice(new PacketSlice(packet));
        }

        internal static bool IsShapeValidSlice(PacketSlice packet)
        {
            return packet.Length >= HeaderSize && packet.Length <= WireProtocol.MaxInnerPayload;
        }

        private static void WriteHeader(byte[] packet, byte kind, byte revision, int room, uint generation,
            uint wave, ushort catalogId, int total)
        {
            WriteUInt32(packet, 0, WireProtocol.Magic);
            packet[4] = Message;
            packet[5] = kind;
            packet[6] = 0;
            packet[7] = revision;
            WriteUInt32(packet, 8, unchecked((uint)room));
            WriteUInt32(packet, 12, generation);
            WriteUInt32(packet, 16, wave);
            WriteUInt16(packet, 20, catalogId);
            WriteUInt16(packet, 22, (ushort)total);
            packet[24] = 0;
            packet[25] = 1;
            WriteUInt16(packet, 26, 0);
        }

        private static void WriteUInt16(byte[] packet, int offset, ushort value)
        {
            packet[offset] = (byte)value;
            packet[offset + 1] = (byte)(value >> 8);
        }

        private static void WriteUInt32(byte[] packet, int offset, uint value)
        {
            packet[offset] = (byte)value;
            packet[offset + 1] = (byte)(value >> 8);
            packet[offset + 2] = (byte)(value >> 16);
            packet[offset + 3] = (byte)(value >> 24);
        }

        private static void WriteSingle(byte[] packet, int offset, float value)
        {
            WriteUInt32(packet, offset, new ChallengeCircleWireBits { Single = value }.Word);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
