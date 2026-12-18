using System;
using EtgMultiplayer;

public static class BashelliskDeathWireTests
{
    static int checks;
    static void Check(bool ok, string name)
    { checks++; if (!ok) throw new Exception(name); }
    static BashelliskDeathWire.Frame Frame(int count, uint sequence = 1, ushort enemy = 0)
    {
        var parts = new BashelliskDeathWire.Part[count];
        for (int i = 0; i < count; i++)
            parts[i] = new BashelliskDeathWire.Part { Id = (ushort)(i + 256), Collection = 7,
                Sprite = (ushort)i, Flags = 31, X = i, ScaleX = -1, SpriteScaleY = 2, A = 255 };
        return new BashelliskDeathWire.Frame { Enemy = enemy, Sequence = sequence, Parts = parts };
    }
    static byte[][] Encode(int count, uint sequence = 1, ushort enemy = 0)
    { return BashelliskDeathWire.Encode(Frame(count, sequence, enemy), WireProtocol.Revision); }
    public static void Main()
    {
        try { Run(); }
        catch (Exception error) { Console.WriteLine("FAIL " + error.Message); Environment.Exit(1); }
    }
    private static void Run()
    {
        byte revision = WireProtocol.Revision;
        Check(!BashelliskDeathWire.Valid(null, revision), "null");
        Check(!BashelliskDeathWire.Valid(new byte[19], revision), "short");
        for (int count = 0; count <= BashelliskDeathWire.MaxParts; count++)
        {
            byte[][] packets = Encode(count);
            var assembler = new BashelliskDeathWire.Assembler(0);
            BashelliskDeathWire.Frame result = null;
            for (int i = packets.Length - 1; i >= 0; i--)
            {
                Check(BashelliskDeathWire.Valid(packets[i], revision), "valid bounded chunk");
                result = assembler.Accept(packets[i], revision);
                if (i > 0) Check(result == null, "partial frame cannot apply");
            }
            Check(result != null && result.Parts.Length == count && !result.Ended, "complete frame");
            if (count > 0)
                Check(result.Parts[count - 1].Id == count + 255 && result.Parts[count - 1].X == count - 1
                    && result.Parts[0].ScaleX == -1 && result.Parts[0].SpriteScaleY == 2
                    && result.Parts[0].Flags == 31 && result.Parts[0].A == 255, "pose and identity roundtrip");
            Check(assembler.Accept(packets[0], revision) == null, "duplicate applied frame");
        }
        Check(BashelliskDeathWire.Encode(Frame(256), revision) == null, "part count cap");
        Check(BashelliskDeathWire.Encode(Frame(1, 0), revision) == null, "zero sequence");
        var duplicate = Frame(2); duplicate.Parts[1].Id = duplicate.Parts[0].Id;
        Check(BashelliskDeathWire.Encode(duplicate, revision) == null, "duplicate encode identity");
        foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 10001f })
            for (int offset = 12; offset <= 44; offset += 4)
            {
                byte[] packet = Encode(1)[0];
                Array.Copy(BitConverter.GetBytes(bad), 0, packet, BashelliskDeathWire.HeaderSize + offset, 4);
                Check(!BashelliskDeathWire.Valid(packet, revision), "nonfinite or out of bound pose");
            }
        foreach (int offset in new[] { 0, 4, 5, 18, 19, 23, 26, 27 })
        {
            byte[] packet = Encode(1)[0]; packet[offset] ^= 128;
            Check(!BashelliskDeathWire.Valid(packet, revision), "header or reserved corruption");
        }
        byte[] flags = Encode(1)[0]; flags[22] = 32;
        Check(!BashelliskDeathWire.Valid(flags, revision), "unknown sprite flag");
        byte[] zeroCollection = Encode(1)[0]; Array.Clear(zeroCollection, 28, 4);
        Check(!BashelliskDeathWire.Valid(zeroCollection, revision), "missing collection identity");
        byte[] extra = new byte[Encode(1)[0].Length + 1];
        Array.Copy(Encode(1)[0], extra, extra.Length - 1);
        Check(!BashelliskDeathWire.Valid(extra, revision), "trailing byte");
        var a = new BashelliskDeathWire.Assembler(0);
        byte[][] split = Encode(22);
        Check(a.Accept(split[0], revision) == null, "first chunk pending");
        byte[][] foreign = Encode(22, 1, 65535);
        Check(a.Accept(foreign[1], revision) == null, "foreign owner cannot finish frame");
        byte[] saved = (byte[])split[0].Clone();
        split[0][32] = 99;
        Check(a.Accept(split[1], revision).Parts[0].X == 0, "ingress clone");
        Check(new BashelliskDeathWire.Assembler(65535).Accept(Encode(0, 1, 65535)[0], revision) != null,
            "full owner range");
        a = new BashelliskDeathWire.Assembler(0);
        split = Encode(22);
        a.Accept(split[0], revision);
        split[1][20] = saved[20]; split[1][21] = saved[21];
        Check(a.Accept(split[1], revision) == null, "cross-chunk duplicate identity");
        Check(a.Accept(Encode(0, 2)[0], revision) != null, "new complete frame repairs poisoned partial");
        a = new BashelliskDeathWire.Assembler(0);
        a.Accept(Encode(22, 2)[0], revision);
        Check(a.Accept(Encode(0, 1)[0], revision) == null, "old frame cannot replace newer incomplete");
        Check(a.Accept(Encode(0, 3)[0], revision) != null, "new empty frame not terminal");
        var end = Frame(0, 4); end.Ended = true;
        Check(a.Accept(BashelliskDeathWire.Encode(end, revision)[0], revision).Ended, "explicit terminal");
        Check(a.Accept(Encode(1, 5)[0], revision) == null, "terminal cannot resurrect on newer frame");
        end.Parts = Frame(1).Parts;
        Check(BashelliskDeathWire.Encode(end, revision) == null, "terminal carries no live parts");
        a = new BashelliskDeathWire.Assembler(0);
        Check(a.Accept(Encode(0, uint.MaxValue)[0], revision) != null, "maximum sequence");
        Check(a.Accept(Encode(0, 1)[0], revision) != null, "serial wrap");
        var particle = new BashelliskDeathWire.Frame { Enemy = 0, Sequence = 9, Parts = new[] {
            new BashelliskDeathWire.Part { Id = 700, Kind = BashelliskDeathWire.KindParticle,
                Collection = BossChildrenWire.Key(BashelliskDeathWire.ParticleKeyPrefix + "vfx_explosion_subsidiary_001"),
                X = 1, Y = 2, Z = 3, Angle = 45, AngleX = 180, AngleY = 15, ScaleZ = 2,
                ScaleX = 1, ScaleY = 1, Age = 2.5f, Seed = 0x11223344u } } };
        byte[][] particlePacket = BashelliskDeathWire.Encode(particle, revision);
        Check(particlePacket != null && BashelliskDeathWire.Valid(particlePacket[0], revision), "particle part encodes");
        foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 10001f })
            for (int offset = 12; offset <= 44; offset += 4)
            {
                if (offset == 40) continue;
                byte[] corrupt = (byte[])particlePacket[0].Clone();
                Array.Copy(BitConverter.GetBytes(bad), 0, corrupt, BashelliskDeathWire.HeaderSize + offset, 4);
                Check(!BashelliskDeathWire.Valid(corrupt, revision), "particle nonfinite or out of bound pose");
            }
        for (int offset = 52; offset <= 60; offset += 4)
        {
            foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 10001f })
            {
                byte[] corrupt = (byte[])particlePacket[0].Clone();
                Array.Copy(BitConverter.GetBytes(bad), 0, corrupt, BashelliskDeathWire.HeaderSize + offset, 4);
                Check(!BashelliskDeathWire.Valid(corrupt, revision), "particle full transform finite bounds");
            }
            byte[] spriteExtension = Encode(1)[0];
            Array.Copy(BitConverter.GetBytes(1f), 0, spriteExtension, BashelliskDeathWire.HeaderSize + offset, 4);
            Check(!BashelliskDeathWire.Valid(spriteExtension, revision), "sprite cannot carry particle transform extension");
        }
        var particleRound = new BashelliskDeathWire.Assembler(0);
        BashelliskDeathWire.Frame particleFrame = particleRound.Accept(particlePacket[0], revision);
        Check(particleFrame != null && particleFrame.Parts[0].Kind == BashelliskDeathWire.KindParticle
            && particleFrame.Parts[0].Sprite == 0 && particleFrame.Parts[0].Collection
                == BossChildrenWire.Key(BashelliskDeathWire.ParticleKeyPrefix + "vfx_explosion_subsidiary_001")
            && particleFrame.Parts[0].X == 1 && particleFrame.Parts[0].Angle == 45
            && particleFrame.Parts[0].Age == 2.5f && particleFrame.Parts[0].Seed == 0x11223344u,
            "particle part roundtrip with age and raw uint seed");
        Check(particleFrame.Parts[0].AngleX == 180 && particleFrame.Parts[0].AngleY == 15
            && particleFrame.Parts[0].ScaleZ == 2, "particle full transform roundtrip");
        // Raw-uint seed roundtrip: every 32-bit seed value is legal, including ones
        // whose FLOAT bit pattern is NaN/Infinity (0x7FC00000, 0x7F800000) or all
        // ones. These must survive the wire untouched rather than being finite-checked
        // away, which is exactly the review's rejection of a float-as-seed encoding.
        foreach (uint rawSeed in new uint[] { 0u, 1u, 0xFFFFFFFFu, 0x7FC00000u, 0x7F800000u, 0xFFC00000u })
        {
            var seedFrame = new BashelliskDeathWire.Frame { Enemy = 0, Sequence = 12, Parts = new[] {
                new BashelliskDeathWire.Part { Id = 710, Kind = BashelliskDeathWire.KindParticle,
                    Collection = BossChildrenWire.Key(BashelliskDeathWire.ParticleKeyPrefix + "vfx_explosion_subsidiary_001"),
                    Age = 0.5f, Seed = rawSeed } } };
            byte[][] seedPacket = BashelliskDeathWire.Encode(seedFrame, revision);
            Check(seedPacket != null && BashelliskDeathWire.Valid(seedPacket[0], revision),
                "uint seed encodes: " + rawSeed);
            var seedRound = new BashelliskDeathWire.Assembler(0).Accept(seedPacket[0], revision);
            Check(seedRound != null && seedRound.Parts[0].Seed == rawSeed,
                "uint seed roundtrips exactly: " + rawSeed);
        }
        // A particle cannot smuggle a sprite frame: that byte range must stay empty so
        // the two part kinds can never be conflated.
        var badParticle = new BashelliskDeathWire.Frame { Enemy = 0, Sequence = 10, Parts = new[] {
            new BashelliskDeathWire.Part { Id = 701, Kind = BashelliskDeathWire.KindParticle,
                Collection = 7, Sprite = 3 } } };
        Check(BashelliskDeathWire.Encode(badParticle, revision) == null, "particle cannot carry a sprite frame");
        // A particle age must stay non-negative and finite; a negative age is refused
        // so a client can never be told to seek an effect before its own start.
        byte[] negativeAge = Encode(1)[0];
        negativeAge[23] = BashelliskDeathWire.KindParticle;
        negativeAge[26] = negativeAge[27] = 0;
        Array.Copy(BitConverter.GetBytes(-1f), 0, negativeAge, BashelliskDeathWire.HeaderSize + 36, 4);
        Check(!BashelliskDeathWire.Valid(negativeAge, revision), "particle negative age rejected");
        // Negative kind-byte tests for the extension: an unknown discriminator is
        // refused, and the old (pre-extension) reserved byte 0 still means a sprite.
        byte[] unknownKind = Encode(1)[0]; unknownKind[23] = 3;
        Check(!BashelliskDeathWire.Valid(unknownKind, revision), "unknown part kind rejected");
        byte[] legacyKind = Encode(1)[0]; legacyKind[23] = 0;
        Check(BashelliskDeathWire.Valid(legacyKind, revision), "legacy kind byte still reads as a sprite");
        // Wrong-resource: a particle part naming a bare sprite key must not validate
        // its pose as a particle once a sprite frame is present.
        byte[] wrongResource = Encode(1)[0];
        wrongResource[23] = BashelliskDeathWire.KindParticle;
        Array.Copy(BitConverter.GetBytes((ushort)9), 0, wrongResource, BashelliskDeathWire.HeaderSize + 4, 2);
        Check(!BashelliskDeathWire.Valid(wrongResource, revision), "particle naming a sprite frame rejected");
        var clipped = Frame(1);
        clipped.Parts[0].Kind = BashelliskDeathWire.KindClippedSprite;
        clipped.Parts[0].ClipLeft = .2f; clipped.Parts[0].ClipBottom = .3f;
        clipped.Parts[0].ClipRight = .8f; clipped.Parts[0].ClipTop = .9f;
        byte[] clipPacket = BashelliskDeathWire.Encode(clipped, revision)[0];
        var clipRound = new BashelliskDeathWire.Assembler(0).Accept(clipPacket, revision);
        Check(clipRound.Parts[0].Kind == BashelliskDeathWire.KindClippedSprite
            && clipRound.Parts[0].ClipLeft == .2f && clipRound.Parts[0].ClipBottom == .3f
            && clipRound.Parts[0].ClipRight == .8f && clipRound.Parts[0].ClipTop == .9f,
            "clipped bounds roundtrip");
        for (int offset = 64; offset <= 76; offset += 4)
        {
            foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 10001f })
            {
                byte[] corrupt = (byte[])clipPacket.Clone();
                Array.Copy(BitConverter.GetBytes(bad), 0, corrupt, BashelliskDeathWire.HeaderSize + offset, 4);
                Check(!BashelliskDeathWire.Valid(corrupt, revision), "clipped bounds finite");
            }
            byte[] nonClipped = Encode(1)[0];
            Array.Copy(BitConverter.GetBytes(.5f), 0, nonClipped, BashelliskDeathWire.HeaderSize + offset, 4);
            Check(!BashelliskDeathWire.Valid(nonClipped, revision), "plain sprite cannot carry clip extension");
        }
        clipped.Parts[0].ClipLeft = 1f;
        Check(BashelliskDeathWire.Encode(clipped, revision) == null, "inverted horizontal clip rejected");
        clipped.Parts[0].ClipLeft = .2f; clipped.Parts[0].ClipBottom = 1f;
        Check(BashelliskDeathWire.Encode(clipped, revision) == null, "inverted vertical clip rejected");
        var mixed = Frame(BashelliskDeathWire.MaxParts);
        for (int i = 0; i < mixed.Parts.Length; i++)
        {
            mixed.Parts[i].Kind = i % 2 == 0 ? BashelliskDeathWire.KindClippedSprite : BashelliskDeathWire.KindSprite;
            mixed.Parts[i].ClipLeft = .2f;
        }
        var mixedAssembler = new BashelliskDeathWire.Assembler(0);
        var mixedPackets = BashelliskDeathWire.Encode(mixed, revision);
        BashelliskDeathWire.Frame mixedRound = null;
        for (int i = mixedPackets.Length - 1; i >= 0; --i)
        {
            Check(mixedPackets[i].Length <= WireProtocol.MaxInnerPayload, "mixed clipped frame bounded");
            mixedRound = mixedAssembler.Accept(mixedPackets[i], revision);
            if (i != 0) Check(mixedRound == null, "mixed clipped frame remains atomic");
        }
        Check(mixedRound.Parts.Length == BashelliskDeathWire.MaxParts
            && mixedRound.Parts[0].ClipLeft == .2f && mixedRound.Parts[1].ClipLeft == 0f,
            "mixed clipped and ordinary parts retain distinct fields");
        Console.WriteLine("BASHELLISK-DEATH-WIRE PASS checks=" + checks + " nativeNetworkExecution=False");
    }
}
