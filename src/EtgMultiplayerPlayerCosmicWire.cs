using System;
using System.Runtime.InteropServices;
using System.Text;

namespace EtgMultiplayer
{
    internal static class PlayerCosmicWire
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct PlayerCosmicWireNative32
        {
            [FieldOffset(0)] public uint Value;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void CopyTo(byte[] target, int offset)
            {
                target[offset] = b0;
                target[offset + 1] = b1;
                target[offset + 2] = b2;
                target[offset + 3] = b3;
            }
        }

        internal const byte Message = 0x27;
        internal const byte CanonicalRoot = 1, CanonicalBinding = 2;
        internal const string EeveeShader = "Brave/PlayerShaderEevee";
        internal const string NoStencilShader = "Brave/PlayerShaderNoStencil";
        internal const int HeaderSize = 13;

        internal sealed class Frame
        {
            internal byte Slot, Flags;
            internal uint Sequence;
            internal string Shader = "";
        }

        internal static byte[] Encode(Frame frame, byte revision)
        {
            byte[] shader = Encoding.UTF8.GetBytes(frame.Shader);
            if (shader.Length > byte.MaxValue) return null;
            byte[] packet = new byte[HeaderSize + shader.Length];
            new PlayerCosmicWireNative32 { Value = WireProtocol.Magic }.CopyTo(packet, 0);
            packet[4] = Message;
            packet[5] = frame.Slot;
            packet[6] = revision;
            packet[7] = frame.Flags;
            new PlayerCosmicWireNative32 { Value = frame.Sequence }.CopyTo(packet, 8);
            packet[12] = (byte)shader.Length;
            Array.Copy(shader, 0, packet, HeaderSize, shader.Length);
            return packet;
        }

        internal static bool Valid(byte[] packet, byte revision)
        {
            return ValidRange(packet, 0, packet == null ? 0 : packet.Length, revision);
        }

        internal static bool ValidRange(byte[] packet, int start, int packetLength, byte revision)
        {
            return packet != null && packetLength >= HeaderSize
                && BitConverter.ToUInt32(packet, start) == WireProtocol.Magic
                && packet[start + 4] == Message && packet[start + 5] <= 3 && packet[start + 6] == revision
                && (packet[start + 7] & ~(CanonicalRoot | CanonicalBinding)) == 0
                && ((packet[start + 7] & CanonicalBinding) == 0 || (packet[start + 7] & CanonicalRoot) != 0)
                && packetLength == HeaderSize + packet[start + 12];
        }

        internal static Frame ReadValidated(byte[] packet)
        {
            return new Frame { Slot = packet[5], Flags = packet[7],
                Sequence = BitConverter.ToUInt32(packet, 8),
                Shader = Encoding.UTF8.GetString(packet, HeaderSize, packet[12]) };
        }
    }
}
