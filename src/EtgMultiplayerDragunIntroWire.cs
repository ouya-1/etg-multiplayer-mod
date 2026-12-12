using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // Transient native Dragun VFX and authored eye particles. Static body children
    // remain in B6. Unknown resources fail admission rather than being omitted.
    public static class DragunIntroWire
    {
        public const byte Message = 0xBB;
        // Header: [0-3]magic [4]message [5]flags(End=1) [6-7]total u16 [8-11]sequence
        //         [12-13]enemy u16 [14]chunk [15]chunks [16-17]count u16 [18]revision
        //         [19]0  => the shared sprite lane header (Bashellisk uses the same one).
        public const int HeaderSize = 20, RecordSize = 64, PerPacket = 17, MaxParts = 255;
        public const byte End = 1;
        public const byte KindSprite = 0, KindParticle = 1;
        // Record byte +6 was reserved-zero in every earlier revision; it now carries Layer.
        public const byte NoLayer = 0xFF;
        // #92 G1: the near-death conversion's native screen state (white flash and the
        // crackton ambient lift) is not carried by any other lane, so it rides this one.
        // Both records are scalar snapshots of host-native state (no gameplay data):
        //   KindAmbient: X/Y/Z = RenderSettings.ambientLight RGB, Angle = room usesCustomAmbient.
        //   KindFade:    X = Pixelator.fade (1 clear .. 0 covered), Y/Z/Angle = Pixelator.FadeColor RGB,
        //                ScaleX = its alpha. The client writes exactly those native fields, so the
        //                replay is the same value stream Pixelator.OnRenderImage already consumes.
        public const byte KindAmbient = 2, KindFade = 3;
        public const byte KindSpotlight = 4;
        // Fixed ids so a screen record never collides with a sprite/particle identity.
        public const ushort ScreenAmbientId = 1, ScreenFadeId = 2;
        public const string ParticleKeyPrefix = "particle/";
        public sealed class Part
        {
            // KindSprite: authored hand-poof sprite, pose carried as world X/Y/Z/Angle/
            // ScaleX/ScaleY, Sprite is the frame, Collection is the tk2d collection key.
            // KindParticle: authored ThirdEye particle root; Collection is the exact
            // resource key (ParticleKeyPrefix+name), Sprite/SpriteScale stay zero, Age is
            // the host-authoritative effect age and Seed a raw deterministic seed.
            // The extension preserves world X/Y rotation and Z scale.
            public byte Kind;
            public ushort Id, Sprite;
            public byte Flags, R, G, B, A;
            public uint Collection;
            public float X, Y, Z, Angle, ScaleX, ScaleY, SpriteScaleX, SpriteScaleY, Height;
            public float Age;
            public uint Seed;
            public float AngleX, AngleY, ScaleZ = 1f;
            // #318/room-customAmbient: the source object's Unity layer. It is the one identity that
            // separates two authored effects sharing a collection *and* a spriteId
            // (VFX_Enemy_Collection holds the intro hand poof on layer 0 and the Glock muzzleflash
            // on layer 22), so the client can resolve the exact object the host sampled.
            // 0xFF means "not carried" and keeps the old collection-level resolution.
            public byte Layer = NoLayer;
        }
        public sealed class Frame
        {
            public ushort Enemy;
            public uint Sequence;
            public bool Ended;
            public Part[] Parts;
        }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct Native
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public ushort Short;
            [System.Runtime.InteropServices.FieldOffset(0)] public uint Word;
            [System.Runtime.InteropServices.FieldOffset(0)] public float Single;
            [System.Runtime.InteropServices.FieldOffset(0)] public byte B0;
            [System.Runtime.InteropServices.FieldOffset(1)] public byte B1;
            [System.Runtime.InteropServices.FieldOffset(2)] public byte B2;
            [System.Runtime.InteropServices.FieldOffset(3)] public byte B3;

            public void Copy4(byte[] packet, int at)
            {
                packet[at] = B0; packet[at + 1] = B1;
                packet[at + 2] = B2; packet[at + 3] = B3;
            }
        }
        private static void Put16(byte[] packet, int at, ushort value)
        {
            Native bits = new Native { Short = value };
            packet[at] = bits.B0; packet[at + 1] = bits.B1;
        }
        private static void Put32(byte[] packet, int at, uint value)
        {
            new Native { Word = value }.Copy4(packet, at);
        }
        private static void PutFloat(byte[] packet, int at, float value)
        {
            new Native { Single = value }.Copy4(packet, at);
        }
        private static bool Finite(float value)
        { return !float.IsNaN(value) && !float.IsInfinity(value) && Math.Abs(value) <= 10000f; }
        public static byte[][] Encode(Frame frame, byte revision)
        {
            if (frame == null || frame.Sequence == 0 || frame.Parts == null
                || frame.Parts.Length > MaxParts || (frame.Ended && frame.Parts.Length != 0)) return null;
            int chunks = Math.Max(1, (frame.Parts.Length + PerPacket - 1) / PerPacket);
            byte[][] result = new byte[chunks][];
            var ids = new HashSet<ushort>();
            for (int c = 0; c < chunks; c++)
            {
                int count = Math.Min(PerPacket, frame.Parts.Length - c * PerPacket);
                byte[] packet = new byte[HeaderSize + count * RecordSize];
                Put32(packet, 0, WireProtocol.Magic);
                packet[4] = Message; packet[5] = frame.Ended ? End : (byte)0;
                Put16(packet, 6, (ushort)frame.Parts.Length);
                Put32(packet, 8, frame.Sequence);
                Put16(packet, 12, frame.Enemy);
                packet[14] = (byte)c; packet[15] = (byte)chunks;
                Put16(packet, 16, (ushort)count);
                packet[18] = revision;
                for (int i = 0; i < count; i++)
                {
                    Part p = frame.Parts[c * PerPacket + i];
                    if (p == null || !ids.Add(p.Id)) return null;
                    int at = HeaderSize + i * RecordSize;
                    Put16(packet, at, p.Id);
                    packet[at + 2] = p.Flags;
                    packet[at + 3] = p.Kind;
                    Put16(packet, at + 4, p.Sprite);
                    Put32(packet, at + 8, p.Collection);
                    PutFloat(packet, at + 12, p.X);
                    PutFloat(packet, at + 16, p.Y);
                    PutFloat(packet, at + 20, p.Z);
                    PutFloat(packet, at + 24, p.Angle);
                    PutFloat(packet, at + 28, p.ScaleX);
                    PutFloat(packet, at + 32, p.ScaleY);
                    PutFloat(packet, at + 36, p.Kind == KindParticle ? p.Age : p.SpriteScaleX);
                    if (p.Kind != KindParticle) PutFloat(packet, at + 40, p.SpriteScaleY);
                    PutFloat(packet, at + 44, p.Height);
                    if (p.Kind == KindParticle)
                    {
                        Put32(packet, at + 40, p.Seed);
                        PutFloat(packet, at + 52, p.AngleX);
                        PutFloat(packet, at + 56, p.AngleY);
                        PutFloat(packet, at + 60, p.ScaleZ);
                    }
                    packet[at + 6] = p.Layer;
                    packet[at + 48] = p.R; packet[at + 49] = p.G;
                    packet[at + 50] = p.B; packet[at + 51] = p.A;
                }
                if (!Valid(packet, revision)) return null;
                result[c] = packet;
            }
            return result;
        }
        public static bool Valid(byte[] packet, byte revision)
        {
            return packet != null && ValidRange(packet, 0, packet.Length, revision);
        }
        internal static bool ValidRange(byte[] packet, int offset, int length, byte revision)
        {
            if (length < HeaderSize || length > WireProtocol.MaxInnerPayload
                || BitConverter.ToUInt32(packet, offset) != WireProtocol.Magic || packet[offset + 4] != Message
                || (packet[offset + 5] & ~End) != 0 || packet[offset + 18] != revision || packet[offset + 19] != 0
                || BitConverter.ToUInt32(packet, offset + 8) == 0) return false;
            int total = BitConverter.ToUInt16(packet, offset + 6), count = BitConverter.ToUInt16(packet, offset + 16);
            if (total > MaxParts || count > PerPacket || ((packet[offset + 5] & End) != 0 && total != 0)
                || length != HeaderSize + count * RecordSize
                || packet[offset + 15] != Math.Max(1, (total + PerPacket - 1) / PerPacket)
                || packet[offset + 14] >= packet[offset + 15]
                || count != Math.Min(PerPacket, total - packet[offset + 14] * PerPacket)) return false;
            int start = offset + HeaderSize;
            for (int i = 0; i < count; i++)
            {
                int at = start + i * RecordSize;
                byte kind = packet[at + 3];
                if (kind != KindSprite && kind != KindParticle && kind != KindAmbient && kind != KindFade && kind != KindSpotlight)
                    return false;
                ushort sprite = BitConverter.ToUInt16(packet, at + 4);
                ushort id = BitConverter.ToUInt16(packet, at);
                for (int prior = start; prior < at; prior += RecordSize)
                    if (BitConverter.ToUInt16(packet, prior) == id) return false;
                if ((packet[at + 2] & ~31) != 0
                    || (packet[at + 6] != NoLayer && packet[at + 6] > 31)
                    || packet[at + 7] != 0
                    || BitConverter.ToUInt32(packet, at + 8) == 0) return false;
                if (kind == KindParticle
                    && (sprite != 0 || !Finite(BitConverter.ToSingle(packet, at + 36))
                        || BitConverter.ToSingle(packet, at + 36) < 0f
                        || BitConverter.ToSingle(packet, at + 44) != 0f)) return false;
                if (kind == KindSpotlight && (sprite != 0 || BitConverter.ToSingle(packet, at + 24) < 0f
                    || BitConverter.ToSingle(packet, at + 28) < 0f || BitConverter.ToSingle(packet, at + 40) != 0f
                    || BitConverter.ToSingle(packet, at + 44) != 0f)) return false;
                // Screen records carry no sprite identity and no stray tail bytes:
                // KindAmbient keeps only X/Y/Z (ambient RGB) and Angle (usesCustomAmbient 0/1);
                // KindFade keeps X (fade), Y/Z/Angle (colour RGB) and ScaleX (colour alpha).
                if (kind == KindAmbient || kind == KindFade)
                {
                    if (sprite != 0 || BitConverter.ToSingle(packet, at + 44) != 0f) return false;
                    if (kind == KindAmbient
                        && (BitConverter.ToSingle(packet, at + 28) != 0f || BitConverter.ToSingle(packet, at + 32) != 0f)) return false;
                    if (kind == KindFade
                        && (BitConverter.ToSingle(packet, at + 32) != 0f || BitConverter.ToSingle(packet, at + 36) != 0f
                            || BitConverter.ToSingle(packet, at + 40) != 0f)) return false;
                }
                for (int n = 12; n <= 44; n += 4)
                    if (!(kind == KindParticle && n == 40)
                        && !Finite(BitConverter.ToSingle(packet, at + n))) return false;
                for (int n = 52; n <= 60; n += 4)
                    if (kind == KindParticle ? !Finite(BitConverter.ToSingle(packet, at + n))
                        : BitConverter.ToUInt32(packet, at + n) != 0) return false;
            }
            return true;
        }
        public sealed class Assembler
        {
            private readonly ushort enemy;
            private uint sequence, applied;
            private int total;
            private bool ended;
            private byte[][] chunks;
            public Assembler(ushort enemy) { this.enemy = enemy; }
            public Frame Accept(byte[] packet, byte revision)
            {
                if (ended || !Valid(packet, revision) || BitConverter.ToUInt16(packet, 12) != enemy)
                    return null;
                uint incoming = BitConverter.ToUInt32(packet, 8);
                if (!BossChildrenWire.IsNewer(incoming, applied)) return null;
                if (incoming != sequence)
                {
                    if (!BossChildrenWire.IsNewer(incoming, sequence)) return null;
                    sequence = incoming; total = BitConverter.ToUInt16(packet, 6);
                    chunks = new byte[packet[15]][];
                }
                if (total != BitConverter.ToUInt16(packet, 6) || chunks.Length != packet[15]
                    || chunks[packet[14]] != null) return null;
                chunks[packet[14]] = (byte[])packet.Clone();
                foreach (byte[] chunk in chunks) if (chunk == null) return null;
                var parts = new Part[total];
                var ids = new HashSet<ushort>();
                int index = 0;
                foreach (byte[] chunk in chunks)
                    for (int i = 0; i < BitConverter.ToUInt16(chunk, 16); i++)
                    {
                        int at = HeaderSize + i * RecordSize;
                        ushort id = BitConverter.ToUInt16(chunk, at);
                        if (!ids.Add(id)) return null;
                        parts[index++] = new Part { Id = id, Kind = chunk[at + 3], Flags = chunk[at + 2],
                            Sprite = BitConverter.ToUInt16(chunk, at + 4), Collection = BitConverter.ToUInt32(chunk, at + 8),
                            X = BitConverter.ToSingle(chunk, at + 12), Y = BitConverter.ToSingle(chunk, at + 16),
                            Z = BitConverter.ToSingle(chunk, at + 20), Angle = BitConverter.ToSingle(chunk, at + 24),
                            ScaleX = BitConverter.ToSingle(chunk, at + 28), ScaleY = BitConverter.ToSingle(chunk, at + 32),
                            SpriteScaleX = BitConverter.ToSingle(chunk, at + 36), SpriteScaleY = BitConverter.ToSingle(chunk, at + 40),
                            Height = BitConverter.ToSingle(chunk, at + 44),
                            Age = chunk[at + 3] == KindParticle ? BitConverter.ToSingle(chunk, at + 36) : 0f,
                            Seed = chunk[at + 3] == KindParticle ? BitConverter.ToUInt32(chunk, at + 40) : 0u,
                            AngleX = BitConverter.ToSingle(chunk, at + 52), AngleY = BitConverter.ToSingle(chunk, at + 56),
                            ScaleZ = chunk[at + 3] == KindParticle ? BitConverter.ToSingle(chunk, at + 60) : 1f,
                            R = chunk[at + 48], G = chunk[at + 49], B = chunk[at + 50], A = chunk[at + 51],
                            Layer = chunk[at + 6] };
                    }
                applied = incoming;
                ended = (packet[5] & End) != 0;
                return new Frame { Enemy = enemy, Sequence = incoming, Ended = ended, Parts = parts };
            }
        }
    }
}
