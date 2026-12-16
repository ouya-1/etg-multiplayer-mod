using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Text;

namespace EtgMultiplayer
{
    // #318：完整、可替换的原生表现事实；外层 world envelope 负责 session/floor。
    public static class TreadnaughtPresentationWire
    {
        public const byte Message = 0xD5, Flyer = 1, Pop = 2;
        public const byte Emission = 1, Render = 2, Active = 4;
        public const int HeaderSize = 24, ParticleSize = 12, SpriteSize = 52;
        public const int MaxParticles = 24, MaxSprites = 8, MaxOwners = 32;
        public const float SampleInterval = .05f, StaleAfter = .35f;
        public sealed class Particle
        {
            public uint Path, Resource;
            public ushort Component;
            public byte Flags;
        }
        public sealed class Sprite
        {
            public uint Id, Collection, Material;
            public ushort Frame;
            public byte Kind, Flags, Layer;
            public float X, Y, Z, Angle, ScaleX = 1, ScaleY = 1, Height;
            public byte R = 255, G = 255, B = 255, A = 255;
        }
        public sealed class Frame
        {
            public ushort Enemy, PathCount;
            public uint Sequence, PathHash;
            public Particle[] Particles = new Particle[0];
            public Sprite[] Sprites = new Sprite[0];
        }
        public static uint Key(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            uint hash = 2166136261;
            foreach (byte value in Encoding.UTF8.GetBytes(text)) hash = unchecked((hash ^ value) * 16777619);
            return hash == 0 ? 1u : hash;
        }
        private static ulong Identity(Particle part) { return ((ulong)part.Path << 16) | part.Component; }
        public static uint PathsHash(Particle[] parts)
        {
            if (parts == null) return 0;
            var sorted = new List<Particle>(parts);
            if (sorted.Contains(null)) return 0;
            sorted.Sort(delegate(Particle a, Particle b) { return Identity(a).CompareTo(Identity(b)); });
            uint hash = 2166136261;
            foreach (Particle part in sorted)
            {
                var bits = new TreadWireBits { ULONG = Identity(part) };
                unchecked
                {
                    hash = (hash ^ bits.B0) * 16777619;
                    hash = (hash ^ bits.B1) * 16777619;
                    hash = (hash ^ bits.B2) * 16777619;
                    hash = (hash ^ bits.B3) * 16777619;
                    hash = (hash ^ bits.B4) * 16777619;
                    hash = (hash ^ bits.B5) * 16777619;
                    hash = (hash ^ bits.B6) * 16777619;
                    hash = (hash ^ bits.B7) * 16777619;
                }
            }
            return hash == 0 ? 1u : hash;
        }
        private static bool Finite(float value, float limit)
        { return !float.IsNaN(value) && !float.IsInfinity(value) && Math.Abs(value) <= limit; }
        public static bool ValidFrame(Frame frame)
        {
            if (frame == null || frame.Sequence == 0 || frame.Particles == null || frame.Sprites == null
                || frame.Particles.Length > MaxParticles || frame.Sprites.Length > MaxSprites
                || frame.PathCount != frame.Particles.Length || frame.PathHash == 0
                || frame.PathHash != PathsHash(frame.Particles)) return false;
            var paths = new HashSet<ulong>();
            foreach (Particle part in frame.Particles)
                if (part == null || part.Path == 0 || part.Resource == 0 || part.Component >= MaxParticles
                    || (part.Flags & ~7) != 0 || !paths.Add(Identity(part))) return false;
            var ids = new HashSet<uint>();
            foreach (Sprite part in frame.Sprites)
                if (part == null || !ids.Add(part.Id) || part.Collection == 0 || part.Material == 0
                    || (part.Kind != Flyer && part.Kind != Pop) || (part.Flags & ~15) != 0 || part.Layer > 31
                    || !Finite(part.X, 10000) || !Finite(part.Y, 10000) || !Finite(part.Z, 10000)
                    || !Finite(part.Angle, 360) || !Finite(part.ScaleX, 16) || !Finite(part.ScaleY, 16)
                    || !Finite(part.Height, 128)) return false;
            return true;
        }
        public static byte[] Encode(Frame frame, byte revision)
        {
            if (!ValidFrame(frame)) return null;
            byte[] data = new byte[HeaderSize + ParticleSize * frame.Particles.Length + SpriteSize * frame.Sprites.Length];
            Put(data, 0, WireProtocol.Magic);
            data[4] = Message; data[6] = (byte)frame.Particles.Length; data[7] = revision;
            Put(data, 8, frame.Sequence); Put(data, 12, frame.Enemy);
            data[14] = (byte)frame.Sprites.Length;
            Put(data, 16, frame.PathHash); Put(data, 20, frame.PathCount);
            int at = HeaderSize;
            foreach (Particle part in frame.Particles)
            {
                Put(data, at, part.Path); Put(data, at + 4, part.Component);
                data[at + 6] = part.Flags; Put(data, at + 8, part.Resource); at += ParticleSize;
            }
            foreach (Sprite part in frame.Sprites)
            {
                Put(data, at, part.Id); Put(data, at + 4, part.Collection);
                Put(data, at + 8, part.Frame); data[at + 10] = part.Kind; data[at + 11] = part.Flags;
                float[] pose = { part.X, part.Y, part.Z, part.Angle, part.ScaleX, part.ScaleY, part.Height };
                for (int i = 0; i < pose.Length; i++) Put(data, at + 12 + i * 4, pose[i]);
                data[at + 40] = part.R; data[at + 41] = part.G; data[at + 42] = part.B; data[at + 43] = part.A;
                Put(data, at + 44, part.Material); data[at + 48] = part.Layer; at += SpriteSize;
            }
            return data;
        }
        [StructLayout(LayoutKind.Explicit)]
        private struct TreadWireBits
        {
            [FieldOffset(0)] public ushort USHORT;
            [FieldOffset(0)] public uint UINT;
            [FieldOffset(0)] public float FLOAT;
            [FieldOffset(0)] public ulong ULONG;
            [FieldOffset(0)] public byte B0;
            [FieldOffset(1)] public byte B1;
            [FieldOffset(2)] public byte B2;
            [FieldOffset(3)] public byte B3;
            [FieldOffset(4)] public byte B4;
            [FieldOffset(5)] public byte B5;
            [FieldOffset(6)] public byte B6;
            [FieldOffset(7)] public byte B7;
        }
        private static void Put(byte[] data, int at, ushort value)
        {
            var bits = new TreadWireBits { USHORT = value };
            data[at] = bits.B0; data[at + 1] = bits.B1;
        }
        private static void Put(byte[] data, int at, uint value)
        {
            var bits = new TreadWireBits { UINT = value };
            data[at] = bits.B0; data[at + 1] = bits.B1;
            data[at + 2] = bits.B2; data[at + 3] = bits.B3;
        }
        private static void Put(byte[] data, int at, float value)
        {
            var bits = new TreadWireBits { FLOAT = value };
            data[at] = bits.B0; data[at + 1] = bits.B1;
            data[at + 2] = bits.B2; data[at + 3] = bits.B3;
        }
        public static bool TryRead(byte[] data, byte revision, out Frame frame)
        {
            return TryReadRange(data, 0, data == null ? 0 : data.Length, revision, out frame);
        }

        private static bool TryReadRange(byte[] data, int packetOffset, int packetLength, byte revision, out Frame frame)
        {
            frame = null;
            if (data == null || packetLength < HeaderSize || BitConverter.ToUInt32(data, packetOffset + 0) != WireProtocol.Magic
                || data[packetOffset + 4] != Message || data[packetOffset + 5] != 0 || data[packetOffset + 7] != revision || data[packetOffset + 15] != 0
                || data[packetOffset + 22] != 0 || data[packetOffset + 23] != 0 || data[packetOffset + 6] > MaxParticles || data[packetOffset + 14] > MaxSprites
                || packetLength != HeaderSize + data[packetOffset + 6] * ParticleSize + data[packetOffset + 14] * SpriteSize) return false;
            var value = new Frame { Enemy = BitConverter.ToUInt16(data, packetOffset + 12), Sequence = BitConverter.ToUInt32(data, packetOffset + 8),
                PathHash = BitConverter.ToUInt32(data, packetOffset + 16), PathCount = BitConverter.ToUInt16(data, packetOffset + 20),
                Particles = new Particle[data[packetOffset + 6]], Sprites = new Sprite[data[packetOffset + 14]] };
            int at = HeaderSize;
            for (int i = 0; i < value.Particles.Length; i++, at += ParticleSize)
            {
                if (data[packetOffset + at + 7] != 0) return false;
                value.Particles[i] = new Particle { Path = BitConverter.ToUInt32(data, packetOffset + at),
                    Component = BitConverter.ToUInt16(data, packetOffset + at + 4), Flags = data[packetOffset + at + 6], Resource = BitConverter.ToUInt32(data, packetOffset + at + 8) };
            }
            for (int i = 0; i < value.Sprites.Length; i++, at += SpriteSize)
            {
                if (data[packetOffset + at + 49] != 0 || data[packetOffset + at + 50] != 0 || data[packetOffset + at + 51] != 0) return false;
                value.Sprites[i] = new Sprite { Id = BitConverter.ToUInt32(data, packetOffset + at), Collection = BitConverter.ToUInt32(data, packetOffset + at + 4),
                    Frame = BitConverter.ToUInt16(data, packetOffset + at + 8), Kind = data[packetOffset + at + 10], Flags = data[packetOffset + at + 11],
                    X = BitConverter.ToSingle(data, packetOffset + at + 12), Y = BitConverter.ToSingle(data, packetOffset + at + 16), Z = BitConverter.ToSingle(data, packetOffset + at + 20),
                    Angle = BitConverter.ToSingle(data, packetOffset + at + 24), ScaleX = BitConverter.ToSingle(data, packetOffset + at + 28),
                    ScaleY = BitConverter.ToSingle(data, packetOffset + at + 32), Height = BitConverter.ToSingle(data, packetOffset + at + 36),
                    R = data[packetOffset + at + 40], G = data[packetOffset + at + 41], B = data[packetOffset + at + 42], A = data[packetOffset + at + 43],
                    Material = BitConverter.ToUInt32(data, packetOffset + at + 44), Layer = data[packetOffset + at + 48] };
            }
            if (!ValidFrame(value)) return false;
            frame = value; return true;
        }
        public static bool Valid(byte[] data, byte revision)
        {
            return ValidRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool ValidRange(byte[] data, int packetOffset, int packetLength, byte revision) { Frame frame; return TryReadRange(data, packetOffset, packetLength, revision, out frame); }
        public static bool Fresh(float at, float now)
        { return Finite(at, float.MaxValue) && Finite(now, float.MaxValue) && now >= at && now - at <= StaleAfter; }
        public sealed class Replay
        {
            public sealed class Entry { public Frame Frame; public float At; }
            private readonly Dictionary<ushort, Entry> frames = new Dictionary<ushort, Entry>();
            public IEnumerable<KeyValuePair<ushort, Entry>> Entries { get { return frames; } }
            public bool Accept(Frame frame, float now, bool tombstoned)
            {
                if (!ValidFrame(frame) || tombstoned || !Finite(now, float.MaxValue)) return false;
                Entry prior;
                if (frames.TryGetValue(frame.Enemy, out prior))
                { if (unchecked((int)(frame.Sequence - prior.Frame.Sequence)) <= 0 || now < prior.At) return false; }
                else if (frames.Count >= MaxOwners) return false;
                frames[frame.Enemy] = new Entry { Frame = frame, At = now }; return true;
            }
            public void Remove(ushort id) { frames.Remove(id); }
            public void Clear() { frames.Clear(); }
        }
    }
}
