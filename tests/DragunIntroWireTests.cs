using System;
using EtgMultiplayer;

public static class DragunIntroWireTests
{
    static int checks;
    static void Check(bool ok, string name)
    { checks++; if (!ok) throw new Exception(name); }
    static DragunIntroWire.Frame Frame(int count, uint sequence = 1, ushort enemy = 0)
    {
        var parts = new DragunIntroWire.Part[count];
        for (int i = 0; i < count; i++)
            parts[i] = new DragunIntroWire.Part { Id = (ushort)(i + 256), Collection = 7,
                Sprite = (ushort)i, Flags = 31, X = i, ScaleX = -1, SpriteScaleY = 2, A = 255 };
        return new DragunIntroWire.Frame { Enemy = enemy, Sequence = sequence, Parts = parts };
    }
    static byte[][] Encode(int count, uint sequence = 1, ushort enemy = 0)
    { return DragunIntroWire.Encode(Frame(count, sequence, enemy), WireProtocol.Revision); }
    public static void Main()
    {
        try { Run(); }
        catch (Exception error) { Console.WriteLine("FAIL " + error.Message); Environment.Exit(1); }
    }
    private static void Run()
    {
        byte revision = WireProtocol.Revision;
        Check(!DragunIntroWire.Valid(null, revision), "null");
        Check(!DragunIntroWire.Valid(new byte[19], revision), "short");
        for (int count = 0; count <= DragunIntroWire.MaxParts; count++)
        {
            byte[][] packets = Encode(count);
            var assembler = new DragunIntroWire.Assembler(0);
            DragunIntroWire.Frame result = null;
            for (int i = packets.Length - 1; i >= 0; i--)
            {
                Check(DragunIntroWire.Valid(packets[i], revision), "valid bounded chunk");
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
        Check(DragunIntroWire.Encode(Frame(256), revision) == null, "part count cap");
        Check(DragunIntroWire.Encode(Frame(1, 0), revision) == null, "zero sequence");
        var duplicate = Frame(2); duplicate.Parts[1].Id = duplicate.Parts[0].Id;
        Check(DragunIntroWire.Encode(duplicate, revision) == null, "duplicate encode identity");
        foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 10001f })
            for (int offset = 12; offset <= 44; offset += 4)
            {
                byte[] packet = Encode(1)[0];
                Array.Copy(BitConverter.GetBytes(bad), 0, packet, DragunIntroWire.HeaderSize + offset, 4);
                Check(!DragunIntroWire.Valid(packet, revision), "nonfinite or out of bound pose");
            }
        foreach (int offset in new[] { 0, 4, 5, 18, 19, 23, 26, 27 })
        {
            byte[] packet = Encode(1)[0]; packet[offset] ^= 128;
            Check(!DragunIntroWire.Valid(packet, revision), "header or reserved corruption");
        }
        // #318/room-customAmbient: record byte +6 now carries the source layer; anything above the
        // engine's 32 layers (and the still-reserved +7) is refused, and the layer round trips.
        byte[] badLayer = Encode(1)[0];
        badLayer[DragunIntroWire.HeaderSize + 6] = 32;
        Check(!DragunIntroWire.Valid(badLayer, revision), "layer above the engine range is refused");
        byte[] reservedLoose = Encode(1)[0];
        reservedLoose[DragunIntroWire.HeaderSize + 7] = 1;
        Check(!DragunIntroWire.Valid(reservedLoose, revision), "record reserved byte stays zero");
        var layered = new DragunIntroWire.Assembler(0);
        var layeredFrame = Frame(1);
        layeredFrame.Parts[0].Layer = 22;
        var layeredPackets = DragunIntroWire.Encode(layeredFrame, revision);
        var layeredBack = layered.Accept(layeredPackets[0], revision);
        Check(layeredBack != null && layeredBack.Parts[0].Layer == 22, "source layer round trips");
        var noLayer = new DragunIntroWire.Assembler(0);
        var noLayerBack = noLayer.Accept(Encode(1)[0], revision);
        Check(noLayerBack != null && noLayerBack.Parts[0].Layer == DragunIntroWire.NoLayer,
            "absent layer decodes as NoLayer");
        byte[] flags = Encode(1)[0]; flags[22] = 32;
        Check(!DragunIntroWire.Valid(flags, revision), "unknown sprite flag");
        byte[] zeroCollection = Encode(1)[0]; Array.Clear(zeroCollection, 28, 4);
        Check(!DragunIntroWire.Valid(zeroCollection, revision), "missing collection identity");
        byte[] extra = new byte[Encode(1)[0].Length + 1];
        Array.Copy(Encode(1)[0], extra, extra.Length - 1);
        Check(!DragunIntroWire.Valid(extra, revision), "trailing byte");
        var a = new DragunIntroWire.Assembler(0);
        byte[][] split = Encode(22);
        Check(a.Accept(split[0], revision) == null, "first chunk pending");
        byte[][] foreign = Encode(22, 1, 65535);
        Check(a.Accept(foreign[1], revision) == null, "foreign owner cannot finish frame");
        byte[] saved = (byte[])split[0].Clone();
        split[0][32] = 99;
        Check(a.Accept(split[1], revision).Parts[0].X == 0, "ingress clone");
        Check(new DragunIntroWire.Assembler(65535).Accept(Encode(0, 1, 65535)[0], revision) != null,
            "full owner range");
        a = new DragunIntroWire.Assembler(0);
        split = Encode(22);
        a.Accept(split[0], revision);
        split[1][20] = saved[20]; split[1][21] = saved[21];
        Check(a.Accept(split[1], revision) == null, "cross-chunk duplicate identity");
        Check(a.Accept(Encode(0, 2)[0], revision) != null, "new complete frame repairs poisoned partial");
        a = new DragunIntroWire.Assembler(0);
        a.Accept(Encode(22, 2)[0], revision);
        Check(a.Accept(Encode(0, 1)[0], revision) == null, "old frame cannot replace newer incomplete");
        Check(a.Accept(Encode(0, 3)[0], revision) != null, "new empty frame not terminal");
        var end = Frame(0, 4); end.Ended = true;
        Check(a.Accept(DragunIntroWire.Encode(end, revision)[0], revision).Ended, "explicit terminal");
        Check(a.Accept(Encode(1, 5)[0], revision) == null, "terminal cannot resurrect on newer frame");
        end.Parts = Frame(1).Parts;
        Check(DragunIntroWire.Encode(end, revision) == null, "terminal carries no live parts");
        a = new DragunIntroWire.Assembler(0);
        Check(a.Accept(Encode(0, uint.MaxValue)[0], revision) != null, "maximum sequence");
        Check(a.Accept(Encode(0, 1)[0], revision) != null, "serial wrap");
        var particle = new DragunIntroWire.Frame { Enemy = 0, Sequence = 9, Parts = new[] {
            new DragunIntroWire.Part { Id = 700, Kind = DragunIntroWire.KindParticle,
                Collection = BossChildrenWire.Key(DragunIntroWire.ParticleKeyPrefix + "ThirdEye"),
                X = 1, Y = 2, Z = 3, Angle = 45, AngleX = 180, AngleY = 15, ScaleZ = 2,
                ScaleX = 1, ScaleY = 1, Age = 2.5f, Seed = 0x11223344u } } };
        byte[][] particlePacket = DragunIntroWire.Encode(particle, revision);
        Check(particlePacket != null && DragunIntroWire.Valid(particlePacket[0], revision), "particle part encodes");
        foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 10001f })
            for (int offset = 12; offset <= 44; offset += 4)
            {
                if (offset == 40) continue;
                byte[] corrupt = (byte[])particlePacket[0].Clone();
                Array.Copy(BitConverter.GetBytes(bad), 0, corrupt, DragunIntroWire.HeaderSize + offset, 4);
                Check(!DragunIntroWire.Valid(corrupt, revision), "particle nonfinite or out of bound pose");
            }
        var particleRound = new DragunIntroWire.Assembler(0);
        DragunIntroWire.Frame particleFrame = particleRound.Accept(particlePacket[0], revision);
        Check(particleFrame.Parts[0].AngleX == 180 && particleFrame.Parts[0].AngleY == 15
            && particleFrame.Parts[0].ScaleZ == 2, "particle full orientation roundtrip");
        for (int offset = 52; offset <= 60; offset += 4)
        {
            foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 10001f })
            {
                byte[] corrupt = (byte[])particlePacket[0].Clone();
                Array.Copy(BitConverter.GetBytes(bad), 0, corrupt, DragunIntroWire.HeaderSize + offset, 4);
                Check(!DragunIntroWire.Valid(corrupt, revision), "particle orientation finite");
            }
            byte[] spriteExtension = Encode(1)[0];
            spriteExtension[DragunIntroWire.HeaderSize + offset] = 1;
            Check(!DragunIntroWire.Valid(spriteExtension, revision), "sprite orientation extension reserved");
        }
        Check(particleFrame != null && particleFrame.Parts[0].Kind == DragunIntroWire.KindParticle
            && particleFrame.Parts[0].Sprite == 0 && particleFrame.Parts[0].Collection
                == BossChildrenWire.Key(DragunIntroWire.ParticleKeyPrefix + "ThirdEye")
            && particleFrame.Parts[0].X == 1 && particleFrame.Parts[0].Angle == 45
            && particleFrame.Parts[0].Age == 2.5f && particleFrame.Parts[0].Seed == 0x11223344u,
            "particle part roundtrip with age and raw uint seed");
        foreach (uint rawSeed in new uint[] { 0u, 1u, 0xFFFFFFFFu, 0x7FC00000u, 0x7F800000u, 0xFFC00000u })
        {
            var seedFrame = new DragunIntroWire.Frame { Enemy = 0, Sequence = 12, Parts = new[] {
                new DragunIntroWire.Part { Id = 710, Kind = DragunIntroWire.KindParticle,
                    Collection = BossChildrenWire.Key(DragunIntroWire.ParticleKeyPrefix + "ThirdEye"),
                    Age = 0.5f, Seed = rawSeed } } };
            byte[][] seedPacket = DragunIntroWire.Encode(seedFrame, revision);
            Check(seedPacket != null && DragunIntroWire.Valid(seedPacket[0], revision),
                "uint seed encodes: " + rawSeed);
            var seedRound = new DragunIntroWire.Assembler(0).Accept(seedPacket[0], revision);
            Check(seedRound != null && seedRound.Parts[0].Seed == rawSeed,
                "uint seed roundtrips exactly: " + rawSeed);
        }
        var badParticle = new DragunIntroWire.Frame { Enemy = 0, Sequence = 10, Parts = new[] {
            new DragunIntroWire.Part { Id = 701, Kind = DragunIntroWire.KindParticle,
                Collection = 7, Sprite = 3 } } };
        Check(DragunIntroWire.Encode(badParticle, revision) == null, "particle cannot carry a sprite frame");
        // The mandatory intro payload is a sprite poof; a sprite part must roundtrip
        // with its frame + collection key, so the client can resolve the exact
        // authored hand-poof sprite without a per-object identity.
        var poof = new DragunIntroWire.Frame { Enemy = 0, Sequence = 11, Parts = new[] {
            new DragunIntroWire.Part { Id = 720, Kind = DragunIntroWire.KindSprite,
                Collection = BossChildrenWire.Key("VFX_Enemy_Collection"), Sprite = 442,
                X = 16.625f, Y = 65.75f, Z = 65.65f, ScaleX = 1, ScaleY = 1, Height = 0.1f, A = 255 } } };
        byte[][] poofPacket = DragunIntroWire.Encode(poof, revision);
        var poofRound = new DragunIntroWire.Assembler(0).Accept(poofPacket[0], revision);
        Check(poofRound != null && poofRound.Parts[0].Kind == DragunIntroWire.KindSprite
            && poofRound.Parts[0].Sprite == 442
            && poofRound.Parts[0].Collection == BossChildrenWire.Key("VFX_Enemy_Collection")
            && poofRound.Parts[0].Height == 0.1f, "intro poof sprite frame roundtrips");
        byte[] negativeAge = Encode(1)[0];
        negativeAge[23] = DragunIntroWire.KindParticle;
        negativeAge[26] = negativeAge[27] = 0;
        Array.Copy(BitConverter.GetBytes(-1f), 0, negativeAge, DragunIntroWire.HeaderSize + 36, 4);
        Check(!DragunIntroWire.Valid(negativeAge, revision), "particle negative age rejected");
        byte[] unknownKind = Encode(1)[0]; unknownKind[23] = 5;
        Check(!DragunIntroWire.Valid(unknownKind, revision), "unknown part kind rejected");
        var spotlight = new DragunIntroWire.Frame { Enemy=0, Sequence=1, Parts=new[] { new DragunIntroWire.Part {
            Kind=DragunIntroWire.KindSpotlight, Id=3, Flags=1, Collection=BossChildrenWire.Key("GBuffer_Custom_DragunSpotlight"),
            X=12, Y=20, Z=20, Angle=50, ScaleX=7.25f, ScaleY=4, SpriteScaleX=11, R=255, G=73, B=107, A=255 } } };
        byte[] lightPacket = DragunIntroWire.Encode(spotlight, revision)[0];
        var lightRound = new DragunIntroWire.Assembler(0).Accept(lightPacket, revision).Parts[0];
        Check(lightPacket.Length == 84 && lightRound.X == 12 && lightRound.Z == 20 && lightRound.Angle == 50
            && lightRound.ScaleX == 7.25f && lightRound.ScaleY == 4 && lightRound.SpriteScaleX == 11,
            "spotlight reuses64 byte record and roundtrips actual values");
        Array.Copy(BitConverter.GetBytes(-1f),0,lightPacket,44,4);
        Check(!DragunIntroWire.Valid(lightPacket,revision), "negative spotlight intensity rejected");
        Array.Copy(BitConverter.GetBytes(Single.NaN),0,lightPacket,44,4);
        Check(!DragunIntroWire.Valid(lightPacket,revision), "nonfinite spotlight intensity rejected");
        byte[] legacyKind = Encode(1)[0]; legacyKind[23] = 0;
        Check(DragunIntroWire.Valid(legacyKind, revision), "legacy kind byte still reads as a sprite");
        byte[] wrongResource = Encode(1)[0];
        wrongResource[23] = DragunIntroWire.KindParticle;
        Array.Copy(BitConverter.GetBytes((ushort)9), 0, wrongResource, DragunIntroWire.HeaderSize + 4, 2);
        Check(!DragunIntroWire.Valid(wrongResource, revision), "particle naming a sprite frame rejected");
        // #92 G1 adds two screen kinds to the same records: the near-death white flash and
        // the crackton ambient lift have no other lane. They must stay bounded, id-fixed and
        // free of any sprite identity.
        Check(DragunIntroWire.KindAmbient == 2 && DragunIntroWire.KindFade == 3
            && DragunIntroWire.ScreenAmbientId == 1 && DragunIntroWire.ScreenFadeId == 2,
            "screen record kinds and fixed ids");
        var screenFrame = new DragunIntroWire.Frame { Enemy = 0, Sequence = 13, Parts = new[] {
            new DragunIntroWire.Part { Id = DragunIntroWire.ScreenAmbientId, Kind = DragunIntroWire.KindAmbient,
                Collection = 1, Flags = 1, X = .92f, Y = .5f, Z = .25f, Angle = 1 },
            new DragunIntroWire.Part { Id = DragunIntroWire.ScreenFadeId, Kind = DragunIntroWire.KindFade,
                Collection = 1, Flags = 1, X = .4f, Y = 1, Z = 1, Angle = 1, ScaleX = 1 } } };
        byte[][] screenPacket = DragunIntroWire.Encode(screenFrame, revision);
        Check(screenPacket != null && DragunIntroWire.Valid(screenPacket[0], revision), "screen records encode");
        DragunIntroWire.Frame screenRound = new DragunIntroWire.Assembler(0).Accept(screenPacket[0], revision);
        Check(screenRound != null && screenRound.Parts.Length == 2
            && screenRound.Parts[0].Kind == DragunIntroWire.KindAmbient
            && screenRound.Parts[0].Id == DragunIntroWire.ScreenAmbientId
            && screenRound.Parts[0].X == .92f && screenRound.Parts[0].Y == .5f
            && screenRound.Parts[0].Z == .25f && screenRound.Parts[0].Angle == 1,
            "ambient record roundtrips");
        Check(screenRound.Parts[1].Kind == DragunIntroWire.KindFade
            && screenRound.Parts[1].Id == DragunIntroWire.ScreenFadeId
            && screenRound.Parts[1].X == .4f && screenRound.Parts[1].Y == 1f
            && screenRound.Parts[1].ScaleX == 1f, "fade record roundtrips");
        byte[] ambientSprite = (byte[])screenPacket[0].Clone();
        ambientSprite[DragunIntroWire.HeaderSize + 4] = 3;
        Check(!DragunIntroWire.Valid(ambientSprite, revision), "screen record cannot name a sprite frame");
        byte[] ambientStray = (byte[])screenPacket[0].Clone();
        Array.Copy(BitConverter.GetBytes(1f), 0, ambientStray, DragunIntroWire.HeaderSize + 28, 4);
        Check(!DragunIntroWire.Valid(ambientStray, revision), "ambient record reserves its scale slots");
        byte[] fadeStray = (byte[])screenPacket[0].Clone();
        Array.Copy(BitConverter.GetBytes(1f), 0, fadeStray,
            DragunIntroWire.HeaderSize + DragunIntroWire.RecordSize + 36, 4);
        Check(!DragunIntroWire.Valid(fadeStray, revision), "fade record reserves its sprite scale slots");
        byte[] fadeTail = (byte[])screenPacket[0].Clone();
        Array.Copy(BitConverter.GetBytes(1f), 0, fadeTail,
            DragunIntroWire.HeaderSize + DragunIntroWire.RecordSize + 52, 4);
        Check(!DragunIntroWire.Valid(fadeTail, revision), "screen record reserves the orientation tail");
        Check(DragunIntroWire.Message == 0xBB, "opcode is 0xBB");
        Console.WriteLine("DRAGUN-INTRO-WIRE PASS checks=" + checks + " nativeNetworkExecution=False");
    }
}
