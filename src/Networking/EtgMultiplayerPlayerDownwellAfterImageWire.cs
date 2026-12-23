using System;
using System.Text;
using System.Collections.Generic;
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
            internal Frame Copy() { return (Frame)MemberwiseClone(); }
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

        // The first record retains the event offsets (8..23 and 52..111).
        // State uses reserved byte 38 as count; extra records follow the strings.
        internal const int RecordSize = 76;

        private static bool Same(float a, float b)
        {
            // Unity's vector and color operators are approximate. Preserve even signed zero.
            return a == b && (a != 0f || 1f / a == 1f / b);
        }

        private static bool Same(Color a, Color b)
        {
            return Same(a.r, b.r) && Same(a.g, b.g) && Same(a.b, b.b) && Same(a.a, b.a);
        }

        private static bool SameHeader(Frame a, Frame b)
        {
            return a.Slot == b.Slot && a.Source == b.Source && a.Generation == b.Generation
                && a.Character == b.Character && a.Layer == b.Layer && a.Ship == b.Ship
                && a.Material == b.Material && a.RenderQueue == b.RenderQueue
                && a.SortingLayer == b.SortingLayer && a.SortingOrder == b.SortingOrder
                && a.CollectionGuid == b.CollectionGuid && a.Shader == b.Shader
                && Same(a.Color, b.Color) && Same(a.DashColor, b.DashColor) && Same(a.OverrideColor, b.OverrideColor)
                && Same(a.Opacity, b.Opacity) && Same(a.Emission, b.Emission)
                && Same(a.EmissiveColorPower, b.EmissiveColorPower) && Same(a.PerpendicularValue, b.PerpendicularValue)
                && Same(a.TextureScale.x, b.TextureScale.x) && Same(a.TextureScale.y, b.TextureScale.y)
                && Same(a.TextureOffset.x, b.TextureOffset.x) && Same(a.TextureOffset.y, b.TextureOffset.y);
        }

        private static bool Printable(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 255) return false;
            for (int i = 0; i < value.Length; i++)
                if (value[i] < 32 || value[i] > 126) return false;
            return true;
        }

        internal static byte[] Encode(Frame frame, byte revision, bool lifecycle)
        {
            return EncodeCore(frame, revision, lifecycle, null, 0, 1);
        }

        internal static byte[] EncodeBatch(List<Frame> frames, int start, byte revision, out int count)
        {
            Frame first = frames[start];
            count = 1;
            if (!Printable(first.CollectionGuid) || !Printable(first.Shader)) return null;
            int size = HeaderSize + first.CollectionGuid.Length + first.Shader.Length;
            while (start + count < frames.Count && count < 255 && size + RecordSize <= WireProtocol.MaxInnerPayload
                && SameHeader(first, frames[start + count]))
            {
                size += RecordSize;
                count++;
            }
            return EncodeCore(first, revision, false, frames, start, count);
        }

        private static byte[] EncodeCore(Frame frame, byte revision, bool lifecycle, List<Frame> frames, int start, int count)
        {
            if (string.IsNullOrEmpty(frame.CollectionGuid) || string.IsNullOrEmpty(frame.Shader)) return null;
            int guidLength = Encoding.UTF8.GetByteCount(frame.CollectionGuid);
            int shaderLength = Encoding.UTF8.GetByteCount(frame.Shader);
            if (guidLength == 0 || guidLength > byte.MaxValue || shaderLength == 0 || shaderLength > byte.MaxValue
                || HeaderSize + guidLength + shaderLength > WireProtocol.MaxInnerPayload) return null;
            int end = HeaderSize + guidLength + shaderLength;
            byte[] packet = new byte[end + RecordSize * (count - 1)];
            if (!lifecycle) packet[38] = (byte)count;
            for (int i = 1; i < count; i++, end += RecordSize)
            {
                Frame f = frames[start + i];
                ProjectileWire.WriteUInt32(packet, end, f.Instance);
                ProjectileWire.WriteUInt32(packet, end + 4, f.Sequence);
                ProjectileWire.WriteUInt32(packet, end + 8, f.SourceTick);
                ProjectileWire.WriteUInt16(packet, end + 12, f.Flags);
                ProjectileWire.WriteUInt16(packet, end + 14, f.Sprite);
                PutVector(packet, end + 16, f.Position); PutVector(packet, end + 28, f.Euler);
                PutVector(packet, end + 40, f.TransformScale); PutVector(packet, end + 52, f.SpriteScale);
                ProjectileWire.WriteSingle(packet, end + 64, f.Height);
                ProjectileWire.WriteSingle(packet, end + 68, f.Remaining);
                ProjectileWire.WriteSingle(packet, end + 72, f.Lifetime);
            }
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
                || start < 0 || start > packet.Length - packetLength) return false;
            bool state = packet[start + 4] == StateMessage;
            int count = state ? packet[start + 38] : 1;
            int end = HeaderSize + packet[start + 7] + packet[start + 33];
            if (BitConverter.ToUInt32(packet, start) != WireProtocol.Magic
                || (packet[start + 4] != StateMessage && packet[start + 4] != EventMessage) || packet[start + 6] != revision
                || packet[start + 5] > 3 || packet[start + 32] > 10 || packet[start + 34] > 31 || packet[start + 35] > 1
                || (!state && packet[start + 38] != 0) || packet[start + 39] != 0 || packet[start + 7] == 0 || packet[start + 33] == 0
                || count == 0 || packetLength != end + (count - 1) * RecordSize
                || BitConverter.ToUInt32(packet, start + 8) == 0 || BitConverter.ToUInt32(packet, start + 12) == 0
                || BitConverter.ToUInt32(packet, start + 24) == 0 || BitConverter.ToUInt32(packet, start + 28) == 0) return false;
            ushort flags = BitConverter.ToUInt16(packet, start + 20);
            if ((flags & ~511) != 0 || ((flags & NativeDestroyed) != 0 ? flags != NativeDestroyed : (flags & Alive) == 0)) return false;
            for (int offset = 52; offset < HeaderSize; offset += 4)
            {
                float value = BitConverter.ToSingle(packet, start + offset);
                if (float.IsNaN(value) || float.IsInfinity(value)) return false;
            }
            if (state && (flags & NativeDestroyed) != 0) return false;
            for (int pos = start + end; pos < start + packetLength; pos += RecordSize)
            {
                flags = BitConverter.ToUInt16(packet, pos + 12);
                if (BitConverter.ToUInt32(packet, pos) == 0 || BitConverter.ToUInt32(packet, pos + 4) == 0
                    || (flags & ~511) != 0 || (flags & (Alive | NativeDestroyed)) != Alive) return false;
                for (int j = 16; j < RecordSize; j += 4)
                {
                    float value = BitConverter.ToSingle(packet, pos + j);
                    if (float.IsNaN(value) || float.IsInfinity(value)) return false;
                }
            }
            for (int offset = HeaderSize; offset < end; offset++)
                if (packet[start + offset] < 32 || packet[start + offset] > 126) return false;
            return true;
        }

        internal static void ReadValidated(byte[] packet, List<Frame> frames)
        {
            frames.Clear();
            Frame first = ReadValidated(packet);
            frames.Add(first);
            int pos = HeaderSize + packet[7] + packet[33];
            for (int i = 1; i < packet[38]; i++, pos += RecordSize)
            {
                Frame f = first.Copy();
                f.Instance = BitConverter.ToUInt32(packet, pos);
                f.Sequence = BitConverter.ToUInt32(packet, pos + 4);
                f.SourceTick = BitConverter.ToUInt32(packet, pos + 8);
                f.Flags = BitConverter.ToUInt16(packet, pos + 12);
                f.Sprite = BitConverter.ToUInt16(packet, pos + 14);
                f.Position = GetVector(packet, pos + 16); f.Euler = GetVector(packet, pos + 28);
                f.TransformScale = GetVector(packet, pos + 40); f.SpriteScale = GetVector(packet, pos + 52);
                f.Height = BitConverter.ToSingle(packet, pos + 64);
                f.Remaining = BitConverter.ToSingle(packet, pos + 68);
                f.Lifetime = BitConverter.ToSingle(packet, pos + 72);
                frames.Add(f);
            }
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
