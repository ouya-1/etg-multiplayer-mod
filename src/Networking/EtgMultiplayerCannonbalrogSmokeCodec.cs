using System;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using UnityEngine;

namespace EtgMultiplayer
{
    // Lossless snapshot body, not a datagram. The transport must frame/chunk it
    // within MaxInnerPayload and validate authority before invoking this codec.
    // One instance is single-threaded. Decoded frames are borrowed until the next
    // successful decode; rejected input never changes the published frame.
    public sealed class CannonbalrogSmokeCodec
    {
        public const int HeaderSize = 16;
        public const int PrefixSize = 8;
        public const int SystemSize = 40;
        public const int ParticleSize = 36;
        public const int MaxBodySize = PrefixSize + 3 * SystemSize + 11000 * ParticleSize;
        public const int MaxEncodedSize = HeaderSize + MaxBodySize;
        private const uint Magic = 0x314D5343; // CSM1, little endian.

        public sealed class Frame
        {
            public ushort EnemyId;
            public uint Sequence;
            public bool Ended;
            public CannonbalrogSmokeSampler.SystemSnapshot[] Systems;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct FloatBits
        {
            [FieldOffset(0)] public float Value;
            [FieldOffset(0)] public uint Bits;
        }

        private readonly byte[] body = new byte[MaxBodySize];
        private Frame current = Buffer();
        private Frame pending = Buffer();

        public bool TryEncode(Frame frame, out byte[] encoded)
        {
            encoded = null;
            int length;
            if (!ValidFrame(frame, out length)) return false;
            Put32(body, 0, frame.Sequence);
            Put16(body, 4, frame.EnemyId);
            body[6] = frame.Ended ? (byte)1 : (byte)0;
            body[7] = 0;
            if (!frame.Ended)
            {
                int offset = PrefixSize + 3 * SystemSize;
                for (int kind = 0; kind < 3; kind++)
                {
                    CannonbalrogSmokeSampler.SystemSnapshot system = frame.Systems[kind];
                    int header = PrefixSize + kind * SystemSize;
                    body[header] = system.Visible ? (byte)1 : (byte)0;
                    body[header + 1] = 0;
                    Put16(body, header + 2, (ushort)system.Count);
                    PutVector(body, header + 4, system.Position);
                    PutVector(body, header + 16, system.Euler);
                    PutVector(body, header + 28, system.Scale);
                    for (int i = 0; i < system.Count; i++, offset += ParticleSize)
                        PutParticle(body, offset, system.Particles[i]);
                }
            }

            // Only the shipped CompressionMode API is available. No lossy
            // quantization or particle-count reduction is used to meet a budget.
            using (var compressed = new MemoryStream())
            {
                using (var compressor = new DeflateStream(compressed, CompressionMode.Compress, true))
                    compressor.Write(body, 0, length);
                bool useCompression = compressed.Length < length;
                int stored = useCompression ? (int)compressed.Length : length;
                encoded = new byte[HeaderSize + stored];
                Put32(encoded, 0, Magic);
                encoded[4] = useCompression ? (byte)1 : (byte)0;
                Put32(encoded, 8, (uint)length);
                Put32(encoded, 12, (uint)stored);
                if (useCompression)
                {
                    compressed.Position = 0;
                    if (!ReadExactly(compressed, encoded, HeaderSize, stored))
                        throw new InvalidOperationException("Cannonbalrog smoke compression read incomplete");
                }
                else BufferCopy(body, 0, encoded, HeaderSize, length);
            }
            return true;
        }

        public bool TryDecode(byte[] encoded, out Frame frame)
        {
            frame = null;
            if (encoded == null || encoded.Length < HeaderSize + 1
                || encoded.Length > MaxEncodedSize || Get32(encoded, 0) != Magic
                || encoded[4] > 1 || encoded[5] != 0 || encoded[6] != 0 || encoded[7] != 0)
                return false;
            uint decodedLength = Get32(encoded, 8), storedLength = Get32(encoded, 12);
            if (decodedLength < PrefixSize || decodedLength > MaxBodySize
                || storedLength != encoded.Length - HeaderSize
                || (encoded[4] == 0 && storedLength != decodedLength)
                || (encoded[4] == 1 && storedLength >= decodedLength))
                return false;
            int length = (int)decodedLength;
            if (encoded[4] == 0)
                BufferCopy(encoded, HeaderSize, body, 0, length);
            else
            {
                try
                {
                    using (var input = new MemoryStream(encoded, HeaderSize, (int)storedLength, false))
                    using (var decompressor = new DeflateStream(input, CompressionMode.Decompress))
                    {
                        if (!ReadExactly(decompressor, body, 0, length)
                            || decompressor.ReadByte() != -1)
                            return false;
                    }
                }
                catch (InvalidDataException) { return false; }
                catch (IOException) { return false; }
            }
            // Validate the entire body before writing any of the borrowed frames.
            if (!ValidBody(length)) return false;
            pending.Sequence = Get32(body, 0);
            pending.EnemyId = Get16(body, 4);
            pending.Ended = body[6] == 1;
            int offset = PrefixSize + 3 * SystemSize;
            for (int kind = 0; kind < 3; kind++)
            {
                CannonbalrogSmokeSampler.SystemSnapshot system = pending.Systems[kind];
                int header = PrefixSize + kind * SystemSize;
                system.Visible = !pending.Ended && body[header] == 1;
                system.Count = pending.Ended ? 0 : Get16(body, header + 2);
                system.Position = pending.Ended ? new Vector3() : GetVector(body, header + 4);
                system.Euler = pending.Ended ? new Vector3() : GetVector(body, header + 16);
                system.Scale = pending.Ended ? new Vector3() : GetVector(body, header + 28);
                for (int i = 0; i < system.Count; i++, offset += ParticleSize)
                    system.Particles[i] = GetParticle(body, offset);
            }
            Frame old = current;
            current = pending;
            pending = old;
            frame = current;
            return true;
        }

        internal static bool ValidFrame(Frame frame, out int length)
        {
            length = PrefixSize;
            if (frame == null || frame.Sequence == 0) return false;
            if (frame.Ended) return true;
            if (frame.Systems == null || frame.Systems.Length != 3) return false;
            length += 3 * SystemSize;
            for (int kind = 0; kind < 3; kind++)
            {
                CannonbalrogSmokeSampler.SystemSnapshot system = frame.Systems[kind];
                if (system == null || system.Particles == null || system.Count < 0
                    || system.Count > CannonbalrogSmokeResources.Capacity(kind)
                    || system.Count > system.Particles.Length || (!system.Visible && system.Count != 0)
                    || !Finite(system.Position) || !Finite(system.Euler) || !Finite(system.Scale))
                    return false;
                length += system.Count * ParticleSize;
                for (int i = 0; i < system.Count; i++)
                    if (!ValidParticle(system.Particles[i])) return false;
            }
            return true;
        }

        private bool ValidBody(int length)
        {
            if (Get32(body, 0) == 0 || body[6] > 1 || body[7] != 0) return false;
            if (body[6] == 1) return length == PrefixSize;
            if (length < PrefixSize + 3 * SystemSize) return false;
            int expected = PrefixSize + 3 * SystemSize;
            for (int kind = 0; kind < 3; kind++)
            {
                int header = PrefixSize + kind * SystemSize;
                int count = Get16(body, header + 2);
                if (body[header] > 1 || body[header + 1] != 0
                    || count > CannonbalrogSmokeResources.Capacity(kind)
                    || (body[header] == 0 && count != 0)
                    || !Finite(GetVector(body, header + 4))
                    || !Finite(GetVector(body, header + 16))
                    || !Finite(GetVector(body, header + 28)))
                    return false;
                expected += count * ParticleSize;
            }
            if (expected != length) return false;
            for (int offset = PrefixSize + 3 * SystemSize; offset < length; offset += ParticleSize)
                if (!ValidParticle(GetParticle(body, offset))) return false;
            return true;
        }

        private static bool ValidParticle(CannonbalrogSmokeSampler.Particle value)
        {
            return Finite(value.Position) && Finite(value.Size) && value.Size >= 0f
                && Finite(value.Rotation) && Finite(value.StartLifetime) && value.StartLifetime > 0f
                && Finite(value.RemainingLifetime) && value.RemainingLifetime >= 0f
                && value.RemainingLifetime <= value.StartLifetime;
        }

        private static Frame Buffer()
        {
            var systems = new CannonbalrogSmokeSampler.SystemSnapshot[3];
            for (int kind = 0; kind < 3; kind++)
                systems[kind] = new CannonbalrogSmokeSampler.SystemSnapshot(CannonbalrogSmokeResources.Capacity(kind));
            return new Frame { Systems = systems };
        }

        private static bool ReadExactly(Stream source, byte[] destination, int offset, int count)
        {
            while (count > 0)
            {
                int read = source.Read(destination, offset, count);
                if (read <= 0) return false;
                offset += read;
                count -= read;
            }
            return true;
        }

        private static void BufferCopy(byte[] source, int sourceOffset, byte[] destination, int offset, int count)
        { System.Buffer.BlockCopy(source, sourceOffset, destination, offset, count); }
        private static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static bool Finite(Vector3 value) { return Finite(value.x) && Finite(value.y) && Finite(value.z); }
        private static void Put16(byte[] data, int offset, ushort value)
        { data[offset] = (byte)value; data[offset + 1] = (byte)(value >> 8); }
        private static ushort Get16(byte[] data, int offset)
        { return (ushort)(data[offset] | (data[offset + 1] << 8)); }
        private static void Put32(byte[] data, int offset, uint value)
        {
            data[offset] = (byte)value; data[offset + 1] = (byte)(value >> 8);
            data[offset + 2] = (byte)(value >> 16); data[offset + 3] = (byte)(value >> 24);
        }
        private static uint Get32(byte[] data, int offset)
        {
            return (uint)data[offset] | ((uint)data[offset + 1] << 8)
                | ((uint)data[offset + 2] << 16) | ((uint)data[offset + 3] << 24);
        }
        private static void PutFloat(byte[] data, int offset, float value)
        { Put32(data, offset, new FloatBits { Value = value }.Bits); }
        private static float GetFloat(byte[] data, int offset)
        { return new FloatBits { Bits = Get32(data, offset) }.Value; }
        private static void PutVector(byte[] data, int offset, Vector3 value)
        { PutFloat(data, offset, value.x); PutFloat(data, offset + 4, value.y); PutFloat(data, offset + 8, value.z); }
        private static Vector3 GetVector(byte[] data, int offset)
        { return new Vector3(GetFloat(data, offset), GetFloat(data, offset + 4), GetFloat(data, offset + 8)); }
        private static void PutParticle(byte[] data, int offset, CannonbalrogSmokeSampler.Particle value)
        {
            PutVector(data, offset, value.Position);
            PutFloat(data, offset + 12, value.Size);
            PutFloat(data, offset + 16, value.Rotation);
            PutFloat(data, offset + 20, value.StartLifetime);
            PutFloat(data, offset + 24, value.RemainingLifetime);
            data[offset + 28] = value.Color.r; data[offset + 29] = value.Color.g;
            data[offset + 30] = value.Color.b; data[offset + 31] = value.Color.a;
            Put32(data, offset + 32, value.Seed);
        }
        private static CannonbalrogSmokeSampler.Particle GetParticle(byte[] data, int offset)
        {
            return new CannonbalrogSmokeSampler.Particle {
                Position = GetVector(data, offset), Size = GetFloat(data, offset + 12),
                Rotation = GetFloat(data, offset + 16), StartLifetime = GetFloat(data, offset + 20),
                RemainingLifetime = GetFloat(data, offset + 24),
                Color = new Color32(data[offset + 28], data[offset + 29], data[offset + 30], data[offset + 31]),
                Seed = Get32(data, offset + 32)
            };
        }
    }
}
