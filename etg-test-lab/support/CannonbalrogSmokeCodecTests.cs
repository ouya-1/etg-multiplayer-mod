using System;
using System.IO;
using System.IO.Compression;
using EtgMultiplayer;
using UnityEngine;

public static partial class CannonbalrogSmokeTests
{
    static CannonbalrogSmokeCodec.Frame CodecFrame(int main, int trail, int room)
    {
        var frame = new CannonbalrogSmokeCodec.Frame {
            EnemyId = 65535, Sequence = uint.MaxValue,
            Systems = new CannonbalrogSmokeSampler.SystemSnapshot[3]
        };
        int[] counts = { main, trail, room };
        for (int kind = 0; kind < 3; kind++)
        {
            var system = new CannonbalrogSmokeSampler.SystemSnapshot(counts[kind]) {
                Visible = true, Count = counts[kind], Position = new Vector3(-4.25f, 18.75f, -0.5f),
                Euler = new Vector3(90, 150, 270), Scale = new Vector3(-1, 2, 3)
            };
            for (int i = 0; i < system.Count; i++)
                system.Particles[i] = new CannonbalrogSmokeSampler.Particle {
                    Position = new Vector3(kind * 10000 + i * .125f, -18.25f, FromBits(0x80000000)),
                    Size = 1.75f, Rotation = -137.25f, StartLifetime = 3, RemainingLifetime = .7f,
                    Color = new Color32((byte)i, 71, 53, 34),
                    Seed = i % 2 == 0 ? 0xFFC00000U : 0
                };
            frame.Systems[kind] = system;
        }
        return frame;
    }
    static uint Bits(float value) { return BitConverter.ToUInt32(BitConverter.GetBytes(value), 0); }
    static float FromBits(uint value) { return BitConverter.ToSingle(BitConverter.GetBytes(value), 0); }
    static bool Same(Vector3 a, Vector3 b)
    { return Bits(a.x) == Bits(b.x) && Bits(a.y) == Bits(b.y) && Bits(a.z) == Bits(b.z); }
    static bool Same(CannonbalrogSmokeSampler.Particle a, CannonbalrogSmokeSampler.Particle b)
    {
        return Same(a.Position, b.Position) && Bits(a.Size) == Bits(b.Size)
            && Bits(a.Rotation) == Bits(b.Rotation) && Bits(a.StartLifetime) == Bits(b.StartLifetime)
            && Bits(a.RemainingLifetime) == Bits(b.RemainingLifetime) && a.Seed == b.Seed
            && a.Color.r == b.Color.r && a.Color.g == b.Color.g && a.Color.b == b.Color.b && a.Color.a == b.Color.a;
    }
    static bool Same(CannonbalrogSmokeCodec.Frame a, CannonbalrogSmokeCodec.Frame b)
    {
        if (a == null || b == null || a.Sequence != b.Sequence || a.EnemyId != b.EnemyId || a.Ended != b.Ended)
            return false;
        if (a.Ended) return true;
        if (a.Systems == null || b.Systems == null || a.Systems.Length != 3 || b.Systems.Length != 3) return false;
        for (int kind = 0; kind < 3; kind++)
        {
            var x = a.Systems[kind]; var y = b.Systems[kind];
            if (x == null || y == null || x.Visible != y.Visible || x.Count != y.Count
                || !Same(x.Position, y.Position) || !Same(x.Euler, y.Euler) || !Same(x.Scale, y.Scale)
                || x.Particles.Length < x.Count || y.Particles.Length < y.Count) return false;
            for (int i = 0; i < x.Count; i++) if (!Same(x.Particles[i], y.Particles[i])) return false;
        }
        return true;
    }
    static void Word(byte[] bytes, int offset, uint word)
    {
        bytes[offset] = (byte)word; bytes[offset + 1] = (byte)(word >> 8);
        bytes[offset + 2] = (byte)(word >> 16); bytes[offset + 3] = (byte)(word >> 24);
    }
    static byte[] Raw(byte[] encoded)
    {
        if (encoded == null) return new byte[0];
        int length = BitConverter.ToInt32(encoded, 8);
        var result = new byte[CannonbalrogSmokeCodec.HeaderSize + length];
        Array.Copy(encoded, result, CannonbalrogSmokeCodec.HeaderSize);
        result[4] = 0; Word(result, 12, (uint)length);
        if (encoded[4] == 0) Array.Copy(encoded, 16, result, 16, length);
        else
        {
            using (var source = new MemoryStream(encoded, 16, encoded.Length - 16))
            using (var decompressor = new DeflateStream(source, CompressionMode.Decompress))
            {
                int read, position = 16;
                while ((read = decompressor.Read(result, position, result.Length - position)) > 0) position += read;
            }
        }
        return result;
    }
    static byte[] Deflated(byte[] rawBody, int declaredLength)
    {
        using (var memory = new MemoryStream())
        {
            using (var compressor = new DeflateStream(memory, CompressionMode.Compress, true))
                compressor.Write(rawBody, 0, rawBody.Length);
            var packet = new byte[16 + memory.Length];
            Word(packet, 0, 0x314D5343); packet[4] = 1;
            Word(packet, 8, (uint)declaredLength); Word(packet, 12, (uint)memory.Length);
            Array.Copy(memory.ToArray(), 0, packet, 16, (int)memory.Length);
            return packet;
        }
    }
    static void CodecReject(CannonbalrogSmokeCodec codec, byte[] bytes, string label)
    {
        CannonbalrogSmokeCodec.Frame value;
        bool accepted = codec.TryDecode(bytes, out value);
        Check(!accepted && value == null, label);
    }
    static void CodecEncodeReject(Action<CannonbalrogSmokeCodec.Frame> change, string label)
    {
        var frame = CodecFrame(1, 1, 1); change(frame);
        byte[] bytes;
        Check(!new CannonbalrogSmokeCodec().TryEncode(frame, out bytes) && bytes == null, label);
    }
    static void CodecCases()
    {
        var codec = new CannonbalrogSmokeCodec();
        var input = CodecFrame(5000, 1000, 5000);
        byte[] encoded;
        Check(codec.TryEncode(input, out encoded), "codec encode full capacity");
        CannonbalrogSmokeCodec.Frame decoded;
        bool accepted = codec.TryDecode(encoded, out decoded);
        Check(accepted && Same(input, decoded), "codec full capacity bit exact");
        Check(encoded != null && encoded.Length < CannonbalrogSmokeCodec.MaxEncodedSize && encoded[4] == 1,
            "codec beneficial compression");
        Console.WriteLine("CODEC-SYNTHETIC patterned-11000 encoded=" + (encoded == null ? -1 : encoded.Length)
            + " raw=" + CannonbalrogSmokeCodec.MaxEncodedSize);
        byte[] raw = Raw(encoded);
        Check(raw.Length == CannonbalrogSmokeCodec.MaxEncodedSize
            && CannonbalrogSmokeCodec.MaxBodySize == 396128, "codec maximum body bound");
        Check(codec.TryDecode(raw, out decoded) && Same(input, decoded), "codec raw body decode");
        Check(input.Systems[0].Particles[4999].Position.x == 4999 * .125f
            && Bits(input.Systems[0].Particles[0].Position.z) == 0x80000000
            && input.Systems[1].Particles[0].Seed == 0xFFC00000U, "codec source unchanged");
        var published = decoded;
        var invalid = (byte[])raw.Clone();
        // Last particle, after all systems' headers and nearly all payload.
        Word(invalid, invalid.Length - 12, 0x7FC00000);
        CodecReject(codec, invalid, "codec invalid last particle");
        Check(Same(input, published), "codec failed decode preserves published frame");

        var small = CodecFrame(0, 1, 0);
        small.Sequence = 1; small.EnemyId = 0; small.Systems[2].Visible = false;
        Check(codec.TryEncode(small, out encoded) && codec.TryDecode(encoded, out decoded)
            && Same(small, decoded), "codec shrink hidden and enemy zero");
        var otherBuffer = decoded;
        Check(codec.TryEncode(input, out encoded) && codec.TryDecode(encoded, out decoded)
            && ReferenceEquals(decoded, published) && !ReferenceEquals(decoded, otherBuffer),
            "codec reusable double buffers");
        var ended = new CannonbalrogSmokeCodec.Frame { Sequence = 0xFEC12345, EnemyId = 31789, Ended = true };
        Check(codec.TryEncode(ended, out encoded) && encoded.Length == 24 && encoded[4] == 0,
            "codec unprofitable compression raw fallback");
        Check(codec.TryDecode(encoded, out decoded) && Same(ended, decoded)
            && decoded.Systems[0].Count == 0 && decoded.Systems[1].Count == 0
            && decoded.Systems[2].Count == 0 && !decoded.Systems[0].Visible,
            "codec end clears all systems");

        CodecReject(codec, null, "codec null");
        CodecReject(codec, new byte[0], "codec empty");
        for (int i = 0; i < 16; i++) CodecReject(codec, new byte[i], "codec truncated header " + i);
        byte[] valid;
        codec.TryEncode(CodecFrame(1, 1, 1), out valid);
        valid = Raw(valid);
        Action<byte[]>[] headerChanges = {
            x => x[0] ^= 1, x => x[4] = 2, x => x[5] = 1, x => x[6] = 1, x => x[7] = 1,
            x => Word(x, 8, 7), x => Word(x, 8, uint.MaxValue),
            x => Word(x, 8, CannonbalrogSmokeCodec.MaxBodySize + 1),
            x => Word(x, 12, uint.MaxValue), x => Word(x, 12, (uint)x.Length - 17),
            x => Word(x, 8, (uint)x.Length - 17), x => x[4] = 1
        };
        for (int i = 0; i < headerChanges.Length; i++)
        {
            byte[] bad = (byte[])valid.Clone(); headerChanges[i](bad);
            CodecReject(codec, bad, "codec invalid header " + i);
        }
        byte[] appended = new byte[valid.Length + 1]; Array.Copy(valid, appended, valid.Length);
        CodecReject(codec, appended, "codec trailing bytes");
        byte[] truncated = new byte[valid.Length - 1]; Array.Copy(valid, truncated, truncated.Length);
        CodecReject(codec, truncated, "codec truncated body");
        CodecReject(codec, new byte[CannonbalrogSmokeCodec.MaxEncodedSize + 1], "codec oversized input");

        Action<byte[]>[] bodyChanges = {
            x => Word(x, 16, 0), x => x[22] = 2, x => x[23] = 1, x => x[22] = 1,
            x => x[24] = 2, x => x[25] = 1, x => x[24] = 0,
            x => { x[26] = 0x89; x[27] = 0x13; },
            x => { x[66] = 0xE9; x[67] = 0x03; },
            x => { x[106] = 0x89; x[107] = 0x13; },
            x => { x[26] = 0; x[27] = 0; },
            x => Word(x, 28, 0x7FC00000), x => Word(x, 44, 0x7F800000),
            x => Word(x, 60, 0xFF800000)
        };
        for (int i = 0; i < bodyChanges.Length; i++)
        {
            byte[] bad = (byte[])valid.Clone(); bodyChanges[i](bad);
            CodecReject(codec, bad, "codec invalid body " + i);
        }
        uint[] badFloats = { 0x7FC00000U, 0x7F800000U, 0xFF800000U };
        for (int field = 0; field < 7; field++)
            for (int value = 0; value < badFloats.Length; value++)
            {
                byte[] bad = (byte[])valid.Clone();
                Word(bad, 16 + 128 + field * 4, badFloats[value]);
                CodecReject(codec, bad, "codec nonfinite particle " + field + " " + value);
            }
        int[] badOffsets = { 12, 20, 24, 24 };
        float[] badValues = { -1, 0, -1, 4 };
        for (int i = 0; i < badOffsets.Length; i++)
        {
            byte[] bad = (byte[])valid.Clone(); Word(bad, 144 + badOffsets[i], Bits(badValues[i]));
            CodecReject(codec, bad, "codec particle domain " + i);
        }
        byte[] malformed = Deflated(new byte[256], 256);
        for (int i = 16; i < malformed.Length; i++) malformed[i] = 0xFF;
        CodecReject(codec, malformed, "codec malformed deflate");
        CodecReject(codec, Deflated(new byte[255], 256), "codec short decompression");
        var excessBody = new byte[valid.Length - 16 + 1];
        Array.Copy(valid, 16, excessBody, 0, valid.Length - 16);
        CodecReject(codec, Deflated(excessBody, valid.Length - 16), "codec excess decompression");
        var bomb = new byte[CannonbalrogSmokeCodec.MaxBodySize * 4];
        Array.Copy(valid, 16, bomb, 0, valid.Length - 16);
        CodecReject(codec, Deflated(bomb, valid.Length - 16),
            "codec decompression bomb bounded");

        CodecEncodeReject(x => x.Sequence = 0, "codec encode zero sequence");
        CodecEncodeReject(x => x.Systems = null, "codec encode missing systems");
        CodecEncodeReject(x => x.Systems = new CannonbalrogSmokeSampler.SystemSnapshot[2], "codec encode partial system set");
        CodecEncodeReject(x => x.Systems[2] = null, "codec encode missing system");
        CodecEncodeReject(x => x.Systems[0].Count = -1, "codec encode negative count");
        CodecEncodeReject(x => x.Systems[0].Count = 5001, "codec encode over capacity");
        CodecEncodeReject(x => x.Systems[1].Count = 2, "codec encode missing particle storage");
        CodecEncodeReject(x => x.Systems[1].Visible = false, "codec encode hidden particles");
        CodecEncodeReject(x => x.Systems[0].Position.x = float.NaN, "codec encode invalid position");
        CodecEncodeReject(x => x.Systems[1].Euler.y = float.PositiveInfinity, "codec encode invalid euler");
        CodecEncodeReject(x => x.Systems[2].Scale.z = float.NaN, "codec encode invalid scale");
        CodecEncodeReject(x => x.Systems[2].Particles[0].Size = -1, "codec encode invalid particle");
        Check(!codec.TryEncode(null, out encoded) && encoded == null, "codec encode null");

        var fixture = new Fixture();
        for (int kind = 0; kind < 3; kind++) fixture.systems[kind].live = new[] { Native(12 + kind) };
        var sampler = new CannonbalrogSmokeSampler(new CannonbalrogSmokeResources(fixture.actor));
        sampler.Sample();
        var captured = new CannonbalrogSmokeCodec.Frame {
            Sequence = 17, EnemyId = 0,
            Systems = new[] { sampler.GetSnapshot(0), sampler.GetSnapshot(1), sampler.GetSnapshot(2) }
        };
        Check(codec.TryEncode(captured, out encoded) && codec.TryDecode(encoded, out decoded)
            && Same(captured, decoded), "codec actual sampler roundtrip");
        Check(decoded != null && decoded.Systems[0].Particles[0].Position.x == 12
            && decoded.Systems[1].Particles[0].Size == 1.75f
            && decoded.Systems[2].Particles[0].Color.r == 91, "codec sampled evaluated values");
        Check(fixture.systems[0].reads == 1 && fixture.systems[0].sizeReads == 1
            && fixture.systems[0].colorReads == 1 && fixture.systems[0].live[0].startSize == 99,
            "codec no native resimulation or mutation");

        // Vary every transmitted field, including arbitrary seed/color bits and
        // both count edges. This is synthetic data, not native bandwidth evidence.
        var random = new Random(194707);
        bool allEqual = true;
        for (int iteration = 0; iteration < 40; iteration++)
        {
            var value = iteration == 39 ? CodecFrame(5000, 1000, 5000)
                : CodecFrame(random.Next(50), random.Next(50), random.Next(50));
            value.Sequence = (uint)(iteration + 1);
            for (int kind = 0; kind < 3; kind++)
            {
                var system = value.Systems[kind];
                for (int i = 0; i < system.Count; i++)
                {
                    var p = system.Particles[i];
                    p.Position = new Vector3((float)random.NextDouble() * 500, (float)random.NextDouble() * -500,
                        (float)random.NextDouble() * 20);
                    p.Size = (float)random.NextDouble() * 4;
                    p.Rotation = (float)random.NextDouble() * -360;
                    p.StartLifetime = (float)random.NextDouble() * 10 + .1f;
                    p.RemainingLifetime = p.StartLifetime * (float)random.NextDouble();
                    p.Seed = (uint)random.Next() ^ ((uint)random.Next() << 1);
                    p.Color = new Color32((byte)random.Next(256), (byte)random.Next(256),
                        (byte)random.Next(256), (byte)random.Next(256));
                    system.Particles[i] = p;
                }
            }
            bool ok = codec.TryEncode(value, out encoded) && codec.TryDecode(encoded, out decoded);
            allEqual &= ok && Same(value, decoded);
            if (iteration == 39)
                Console.WriteLine("CODEC-SYNTHETIC randomized-11000 encoded=" + (encoded == null ? -1 : encoded.Length)
                    + " raw=" + CannonbalrogSmokeCodec.MaxEncodedSize);
        }
        Check(allEqual, "codec randomized all fields exact");
    }
}
