using System;

namespace EtgMultiplayer
{
    public static class LichCosmicWire
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct CosmicBytes
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public uint bits;
            [System.Runtime.InteropServices.FieldOffset(0)] public ushort small;
            [System.Runtime.InteropServices.FieldOffset(0)] public byte b0;
            [System.Runtime.InteropServices.FieldOffset(1)] public byte b1;
            [System.Runtime.InteropServices.FieldOffset(2)] public byte b2;
            [System.Runtime.InteropServices.FieldOffset(3)] public byte b3;
        }

        private static void CosmicWrite32(byte[] packet, int offset, uint value)
        {
            CosmicBytes bytes = default(CosmicBytes);
            bytes.bits = value;
            packet[offset] = bytes.b0;
            packet[offset + 1] = bytes.b1;
            packet[offset + 2] = bytes.b2;
            packet[offset + 3] = bytes.b3;
        }

        private static void CosmicWrite16(byte[] packet, int offset, ushort value)
        {
            CosmicBytes bytes = default(CosmicBytes);
            bytes.small = value;
            packet[offset] = bytes.b0;
            packet[offset + 1] = bytes.b1;
        }

        public const byte MsgLichCosmic = 0xFC;
        public const byte Message = MsgLichCosmic;
        public const int HeaderSize = 8;
        public const int MaxTextBytes = 96;
        public const int FixedRecordBytes = 10;

        public static byte[] Build(ushort id, uint sequence, bool active, string shader,
            string texture, byte keywordMask, byte revision)
        {
            byte[] shaderBytes = Text(shader);
            byte[] textureBytes = Text(texture);
            byte[] data = new byte[HeaderSize + FixedRecordBytes + shaderBytes.Length + textureBytes.Length];
            CosmicWrite32(data, 0, unchecked((uint)WireProtocol.Magic));
            data[4] = Message;
            data[6] = 1;
            data[7] = revision;
            int at = HeaderSize;
            CosmicWrite16(data, at, id);
            data[at + 2] = active ? (byte)1 : (byte)0;
            CosmicWrite32(data, at + 3, sequence);
            data[at + 7] = (byte)shaderBytes.Length;
            data[at + 8] = (byte)textureBytes.Length;
            data[at + 9] = keywordMask;
            Array.Copy(shaderBytes, 0, data, at + FixedRecordBytes, shaderBytes.Length);
            Array.Copy(textureBytes, 0, data, at + FixedRecordBytes + shaderBytes.Length, textureBytes.Length);
            return data;
        }

        public static bool Valid(byte[] data, byte revision)
        {
            return ValidSlice(new PacketSlice(data), revision);
        }

        internal static bool ValidSlice(PacketSlice data, byte revision)
        {
            if (data.Length < HeaderSize + FixedRecordBytes) return false;
            if (data.ReadUInt32(0) != WireProtocol.Magic
                || data[4] != Message || data[5] != 0 || data[6] != 1 || data[7] != revision) return false;
            int at = HeaderSize;
            if ((data[at + 2] & ~ActiveFlag) != 0) return false;
            if (data.ReadUInt32(at + 3) == 0) return false;
            int shaderLength = data[at + 7];
            int textureLength = data[at + 8];
            int expected = HeaderSize + FixedRecordBytes + shaderLength + textureLength;
            if (data.Length != expected) return false;
            bool active = (data[at + 2] & ActiveFlag) != 0;
            if (active && (shaderLength == 0 || textureLength == 0)) return false;
            if (!active && (shaderLength != 0 || textureLength != 0 || data[at + 9] != 0)) return false;
            return (data[at + 9] & ~KeywordMask) == 0
                && TextValid(data, at + FixedRecordBytes, shaderLength)
                && TextValid(data, at + FixedRecordBytes + shaderLength, textureLength);
        }

        public static ushort ReadId(byte[] data) { return BitConverter.ToUInt16(data, HeaderSize); }
        public static bool IsActive(byte[] data) { return (data[HeaderSize + 2] & ActiveFlag) != 0; }
        public static uint ReadSequence(byte[] data) { return BitConverter.ToUInt32(data, HeaderSize + 3); }
        public static string ReadShader(byte[] data)
        {
            return System.Text.Encoding.ASCII.GetString(data, HeaderSize + FixedRecordBytes,
                data[HeaderSize + 7]);
        }
        public static string ReadTexture(byte[] data)
        {
            int at = HeaderSize + FixedRecordBytes + data[HeaderSize + 7];
            return System.Text.Encoding.ASCII.GetString(data, at, data[HeaderSize + 8]);
        }
        public static byte ReadKeywords(byte[] data) { return data[HeaderSize + 9]; }

        public const byte ActiveFlag = 1;
        public const byte BrightnessClampOff = 1;
        public const byte KeywordMask = BrightnessClampOff;

        private static byte[] Text(string value)
        {
            if (string.IsNullOrEmpty(value)) return new byte[0];
            byte[] bytes = System.Text.Encoding.ASCII.GetBytes(value);
            if (bytes.Length > MaxTextBytes) return new byte[0];
            return bytes;
        }

        private static bool TextValid(PacketSlice data, int at, int length)
        {
            for (int i = 0; i < length; i++)
            {
                byte value = data[at + i];
                if (value < 0x20 || value > 0x7E) return false;
            }
            return true;
        }
    }
}
