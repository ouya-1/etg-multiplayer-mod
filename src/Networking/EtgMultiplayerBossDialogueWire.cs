using System;
using System.Runtime.InteropServices;
using System.Text;

namespace EtgMultiplayer
{
    // #94：鼠王入场对白的客机重放。
    //
    // 原生 `ResourcefulRatIntroDoer.TalkRaw`（decompiled/ResourcefulRatIntroDoer.cs:96-106）
    // 调 `TextBoxManager.ShowTextBox(位置, 锚点, 5f, plaintext, "ratboss", instant:false)`，
    // 等玩家按继续键再 `ClearTextBox`。客机不跑这条原生协程（副本组件冻结），所以此前
    // `maxTextBoxes=0`（`native94-20261105`，同窗正控 `controlMax=1` 证明采样器可用）。
    //
    // 发**已经解析好的文本**，不发 stringKey：原生 `SelectIntroString`
    // （decompiled/ResourcefulRatIntroDoer.cs:30-75）按 GameStatsManager 标记选不同台词，
    // 让客机自己选会与主机分叉。文本由主机解析后逐字带过来。
    //
    // 布局：header 16B（byte6/byte14 = 负载长度 hi/lo）| X,Y,Z,Seconds 16B | UTF-8 文本。
    public static class BossDialogueWire
    {
        public const byte Message = 0xD6;
        public const int HeaderSize = 16;
        public const int PayloadFixed = 16;              // X,Y,Z,Seconds
        public const int MaxTextBytes = 900;             // MaxInnerPayload 1200-36，留足余量
        public const float RefreshSeconds = 0.2f;

        public const byte FlagVisible = 1;               // 0 = 清除

        public sealed class Frame
        {
            public uint Sequence;
            public ushort Enemy;
            public byte Flags;
            public float X, Y, Z;
            public float Seconds;
            public string Text;
        }

        private static bool Finite(float value)
        { return !float.IsNaN(value) && !float.IsInfinity(value) && Math.Abs(value) <= 10000f; }

        public static byte[] Encode(Frame frame, byte revision)
        {
            if (frame == null || frame.Sequence == 0) return null;
            string text = frame.Text ?? "";
            byte[] utf8 = Encoding.UTF8.GetBytes(text);
            if (utf8.Length > MaxTextBytes) return null;
            int length = PayloadFixed + utf8.Length;
            byte[] packet = new byte[HeaderSize + length];
            Put(packet, 0, WireProtocol.Magic);
            packet[4] = Message;
            packet[5] = frame.Flags;
            packet[6] = (byte)(length >> 8);
            packet[7] = revision;
            Put(packet, 8, frame.Sequence);
            Put(packet, 12, frame.Enemy);
            packet[14] = (byte)(length & 0xFF);
            packet[15] = 0;
            Put(packet, HeaderSize, frame.X);
            Put(packet, HeaderSize + 4, frame.Y);
            Put(packet, HeaderSize + 8, frame.Z);
            Put(packet, HeaderSize + 12, frame.Seconds);
            Array.Copy(utf8, 0, packet, HeaderSize + PayloadFixed, utf8.Length);
            return Valid(packet, revision) ? packet : null;
        }

        public static bool Valid(byte[] packet, byte revision)
        {
            return ValidRange(packet, 0, packet == null ? 0 : packet.Length, revision);
        }

        internal static bool ValidRange(byte[] packet, int packetOffset, int packetLength, byte revision)
        {
            if (packet == null || packetLength < HeaderSize + PayloadFixed
                || packetLength > WireProtocol.MaxInnerPayload
                || BitConverter.ToUInt32(packet, packetOffset + 0) != WireProtocol.Magic
                || packet[packetOffset + 4] != Message || packet[packetOffset + 7] != revision
                || (packet[packetOffset + 5] & ~FlagVisible) != 0 || packet[packetOffset + 15] != 0
                || BitConverter.ToUInt32(packet, packetOffset + 8) == 0) return false;
            int length = (packet[packetOffset + 6] << 8) | packet[packetOffset + 14];
            if (length < PayloadFixed || length > PayloadFixed + MaxTextBytes
                || packetLength != HeaderSize + length) return false;
            for (int n = 0; n < PayloadFixed; n += 4)
                if (!Finite(BitConverter.ToSingle(packet, packetOffset + HeaderSize + n))) return false;
            return true;
        }

        public static bool TryRead(byte[] packet, byte revision, out Frame frame)
        {
            frame = null;
            if (!Valid(packet, revision)) return false;
            int textLength = ((packet[6] << 8) | packet[14]) - PayloadFixed;
            frame = new Frame
            {
                Sequence = BitConverter.ToUInt32(packet, 8),
                Enemy = BitConverter.ToUInt16(packet, 12),
                Flags = packet[5],
                X = BitConverter.ToSingle(packet, HeaderSize),
                Y = BitConverter.ToSingle(packet, HeaderSize + 4),
                Z = BitConverter.ToSingle(packet, HeaderSize + 8),
                Seconds = BitConverter.ToSingle(packet, HeaderSize + 12),
                Text = textLength > 0
                    ? Encoding.UTF8.GetString(packet, HeaderSize + PayloadFixed, textLength) : ""
            };
            return true;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct NativeWord
        {
            [FieldOffset(0)] public uint U32;
            [FieldOffset(0)] public ushort U16;
            [FieldOffset(0)] public float F32;
            [FieldOffset(0)] public byte B0;
            [FieldOffset(1)] public byte B1;
            [FieldOffset(2)] public byte B2;
            [FieldOffset(3)] public byte B3;
        }

        private static void Put(byte[] packet, int offset, uint value)
        {
            NativeWord word = new NativeWord { U32 = value };
            packet[offset] = word.B0;
            packet[offset + 1] = word.B1;
            packet[offset + 2] = word.B2;
            packet[offset + 3] = word.B3;
        }

        private static void Put(byte[] packet, int offset, float value)
        {
            NativeWord word = new NativeWord { F32 = value };
            Put(packet, offset, word.U32);
        }

        private static void Put(byte[] packet, int offset, ushort value)
        {
            NativeWord word = new NativeWord { U16 = value };
            packet[offset] = word.B0;
            packet[offset + 1] = word.B1;
        }
    }
}
