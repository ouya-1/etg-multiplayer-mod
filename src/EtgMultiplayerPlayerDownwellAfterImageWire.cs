using System;
using System.Text;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class PlayerDownwellAfterImageWire
    {
        internal const byte StateMessage = 0xC8, EventMessage = 0x24;
        internal const int HeaderSize = 192;
        internal const ushort Alive = 1, Visible = 2, Active = 4, Emitting = 8, ControllerAlive = 16,
            NativeDestroyed = 32, FlipX = 64, FlipY = 128, Perpendicular = 256;

        internal sealed class Frame
        {
            internal byte Slot, Character, Ship, Layer;
            internal uint Source, Instance, Generation, Sequence, SourceTick;
            internal ushort Flags, Sprite, Material;
            internal string CollectionGuid, Shader;
            internal int RenderQueue, SortingLayer, SortingOrder;
            internal Vector3 Position, Euler, TransformScale, SpriteScale;
            internal Vector2 TextureScale, TextureOffset;
            internal Color Color, DashColor, OverrideColor;
            internal float Height, Remaining, Lifetime, Opacity, Emission, EmissiveColorPower, PerpendicularValue;
        }

        internal static byte[] Encode(Frame frame, byte revision, bool lifecycle)
        {
            if (string.IsNullOrEmpty(frame.CollectionGuid) || string.IsNullOrEmpty(frame.Shader)) return null;
            int guidLength = Encoding.UTF8.GetByteCount(frame.CollectionGuid);
            int shaderLength = Encoding.UTF8.GetByteCount(frame.Shader);
            if (guidLength == 0 || guidLength > byte.MaxValue || shaderLength == 0 || shaderLength > byte.MaxValue
                || HeaderSize + guidLength + shaderLength > WireProtocol.MaxInnerPayload) return null;
            byte[] packet = new byte[HeaderSize + guidLength + shaderLength];
            ProjectileWire.WriteUInt32(packet, 0, WireProtocol.Magic);
            packet[4] = lifecycle ? EventMessage : StateMessage;
            packet[5] = frame.Slot; packet[6] = revision; packet[7] = (byte)guidLength;
            ProjectileWire.WriteUInt32(packet, 8, frame.Instance); ProjectileWire.WriteUInt32(packet, 12, frame.Sequence);
            ProjectileWire.WriteUInt32(packet, 16, frame.SourceTick); ProjectileWire.WriteUInt16(packet, 20, frame.Flags);
            ProjectileWire.WriteUInt16(packet, 22, frame.Sprite); ProjectileWire.WriteUInt32(packet, 24, frame.Source);
            ProjectileWire.WriteUInt32(packet, 28, frame.Generation);
            packet[32] = frame.Character; packet[33] = (byte)shaderLength; packet[34] = frame.Layer; packet[35] = frame.Ship;
            ProjectileWire.WriteUInt16(packet, 36, frame.Material);
            ProjectileWire.WriteUInt32(packet, 40, unchecked((uint)frame.RenderQueue));
            ProjectileWire.WriteUInt32(packet, 44, unchecked((uint)frame.SortingLayer));
            ProjectileWire.WriteUInt32(packet, 48, unchecked((uint)frame.SortingOrder));
            PutVector(packet, 52, frame.Position); PutVector(packet, 64, frame.Euler);
            PutVector(packet, 76, frame.TransformScale); PutVector(packet, 88, frame.SpriteScale);
            ProjectileWire.WriteSingle(packet, 100, frame.Height); ProjectileWire.WriteSingle(packet, 104, frame.Remaining);
            ProjectileWire.WriteSingle(packet, 108, frame.Lifetime); ProjectileWire.WriteSingle(packet, 112, frame.Opacity);
            ProjectileWire.WriteSingle(packet, 116, frame.Emission); ProjectileWire.WriteSingle(packet, 120, frame.EmissiveColorPower);
            ProjectileWire.WriteSingle(packet, 124, frame.PerpendicularValue);
            PutColor(packet, 128, frame.Color); PutColor(packet, 144, frame.DashColor); PutColor(packet, 160, frame.OverrideColor);
            ProjectileWire.WriteSingle(packet, 176, frame.TextureScale.x); ProjectileWire.WriteSingle(packet, 180, frame.TextureScale.y);
            ProjectileWire.WriteSingle(packet, 184, frame.TextureOffset.x); ProjectileWire.WriteSingle(packet, 188, frame.TextureOffset.y);
            Encoding.UTF8.GetBytes(frame.CollectionGuid, 0, frame.CollectionGuid.Length, packet, HeaderSize);
            Encoding.UTF8.GetBytes(frame.Shader, 0, frame.Shader.Length, packet, HeaderSize + guidLength);
            return packet;
        }

        internal static bool Valid(byte[] packet, byte revision)
        {
            return ValidRange(packet, 0, packet == null ? 0 : packet.Length, revision);
        }

        internal static bool ValidRange(byte[] packet, int start, int packetLength, byte revision)
        {
            if (packet == null || packetLength < HeaderSize || packetLength > WireProtocol.MaxInnerPayload
                || BitConverter.ToUInt32(packet, start) != WireProtocol.Magic
                || (packet[start + 4] != StateMessage && packet[start + 4] != EventMessage) || packet[start + 6] != revision
                || packet[start + 5] > 3 || packet[start + 32] > 10 || packet[start + 34] > 31 || packet[start + 35] > 1
                || packet[start + 38] != 0 || packet[start + 39] != 0 || packet[start + 7] == 0 || packet[start + 33] == 0
                || packetLength != HeaderSize + packet[start + 7] + packet[start + 33]
                || BitConverter.ToUInt32(packet, start + 8) == 0 || BitConverter.ToUInt32(packet, start + 12) == 0
                || BitConverter.ToUInt32(packet, start + 24) == 0 || BitConverter.ToUInt32(packet, start + 28) == 0) return false;
            ushort flags = BitConverter.ToUInt16(packet, start + 20);
            if ((flags & ~511) != 0 || ((flags & NativeDestroyed) != 0 ? flags != NativeDestroyed : (flags & Alive) == 0)) return false;
            for (int offset = 52; offset < HeaderSize; offset += 4)
            {
                float value = BitConverter.ToSingle(packet, start + offset);
                if (float.IsNaN(value) || float.IsInfinity(value)) return false;
            }
            for (int offset = HeaderSize; offset < packetLength; offset++)
                if (packet[start + offset] < 32 || packet[start + offset] > 126) return false;
            return true;
        }

        internal static Frame ReadValidated(byte[] packet)
        {
            return new Frame { Slot = packet[5], Character = packet[32], Layer = packet[34], Ship = packet[35],
                Instance = BitConverter.ToUInt32(packet, 8), Sequence = BitConverter.ToUInt32(packet, 12),
                SourceTick = BitConverter.ToUInt32(packet, 16), Flags = BitConverter.ToUInt16(packet, 20),
                Sprite = BitConverter.ToUInt16(packet, 22), Source = BitConverter.ToUInt32(packet, 24),
                Generation = BitConverter.ToUInt32(packet, 28), Material = BitConverter.ToUInt16(packet, 36),
                RenderQueue = BitConverter.ToInt32(packet, 40), SortingLayer = BitConverter.ToInt32(packet, 44),
                SortingOrder = BitConverter.ToInt32(packet, 48), Position = GetVector(packet, 52), Euler = GetVector(packet, 64),
                TransformScale = GetVector(packet, 76), SpriteScale = GetVector(packet, 88), Height = BitConverter.ToSingle(packet, 100),
                Remaining = BitConverter.ToSingle(packet, 104), Lifetime = BitConverter.ToSingle(packet, 108),
                Opacity = BitConverter.ToSingle(packet, 112), Emission = BitConverter.ToSingle(packet, 116),
                EmissiveColorPower = BitConverter.ToSingle(packet, 120), PerpendicularValue = BitConverter.ToSingle(packet, 124),
                Color = GetColor(packet, 128), DashColor = GetColor(packet, 144), OverrideColor = GetColor(packet, 160),
                TextureScale = new Vector2(BitConverter.ToSingle(packet, 176), BitConverter.ToSingle(packet, 180)),
                TextureOffset = new Vector2(BitConverter.ToSingle(packet, 184), BitConverter.ToSingle(packet, 188)),
                CollectionGuid = Encoding.UTF8.GetString(packet, HeaderSize, packet[7]),
                Shader = Encoding.UTF8.GetString(packet, HeaderSize + packet[7], packet[33]) };
        }

        private static Vector3 GetVector(byte[] bytes, int offset)
        { return new Vector3(BitConverter.ToSingle(bytes, offset), BitConverter.ToSingle(bytes, offset + 4), BitConverter.ToSingle(bytes, offset + 8)); }
        private static void PutVector(byte[] bytes, int offset, Vector3 value)
        { ProjectileWire.WriteSingle(bytes, offset, value.x); ProjectileWire.WriteSingle(bytes, offset + 4, value.y); ProjectileWire.WriteSingle(bytes, offset + 8, value.z); }
        private static Color GetColor(byte[] bytes, int offset)
        { return new Color(BitConverter.ToSingle(bytes, offset), BitConverter.ToSingle(bytes, offset + 4), BitConverter.ToSingle(bytes, offset + 8), BitConverter.ToSingle(bytes, offset + 12)); }
        private static void PutColor(byte[] bytes, int offset, Color value)
        { ProjectileWire.WriteSingle(bytes, offset, value.r); ProjectileWire.WriteSingle(bytes, offset + 4, value.g); ProjectileWire.WriteSingle(bytes, offset + 8, value.b); ProjectileWire.WriteSingle(bytes, offset + 12, value.a); }
    }
}
