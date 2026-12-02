using System;
using System.Text;

namespace EtgMultiplayer
{
    internal static class PlayerCosmicWire
    {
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
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), packet, 4);
            packet[4] = Message;
            packet[5] = frame.Slot;
            packet[6] = revision;
            packet[7] = frame.Flags;
            Array.Copy(BitConverter.GetBytes(frame.Sequence), 0, packet, 8, 4);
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
