using System;
using System.Linq;
using EtgMultiplayer;
using UnityEngine;
using State = EtgMultiplayer.BashelliskDeathMaterials.State;
using WireState = EtgMultiplayer.BashelliskDeathWire.MaterialState;

public static partial class BashelliskDeathMaterialsTests
{
    private static State MaterialState(byte kind)
    {
        var state = new State { Kind = kind, Queue = 2457,
            Keywords = kind == 0 ? (ushort)85 : kind == 1 ? (ushort)256 : (ushort)0,
            MainScale = new Vector2(-2, 3), MainOffset = new Vector2(4, -5) };
        if (kind == 0) { state.PaletteScale = new Vector2(6, -7); state.PaletteOffset = new Vector2(8, 9); }
        if (kind == 1) state.Atlas = new Vector4(10, -11, 12, 13);
        for (int i = 0; i < (kind == 0 ? 10 : kind == 1 ? 4 : 2); i++) state.Floats[i] = 20 + i;
        for (int i = 0; i < (kind == 0 ? 3 : 1); i++) state.Colors[i] = new Color(30 + i, -40 - i, 50 + i, .25f);
        return state;
    }
    private static WireState WireStateFor(byte kind = 0)
    { return BashelliskDeathMaterials.ToWire(MaterialState(kind), 65535, 22, int.MinValue, -32768, true); }
    private static byte[] MaterialBytes(byte kind = 0)
    {
        byte[] result = new byte[BashelliskDeathWire.MaterialSize];
        BashelliskDeathWire.WriteMaterial(WireStateFor(kind), result, 0);
        return result;
    }
    private static bool Same(State a, State b)
    {
        return a != null && b != null && a.Kind == b.Kind && a.Queue == b.Queue && a.Keywords == b.Keywords
            && a.MainScale.x == b.MainScale.x && a.MainScale.y == b.MainScale.y
            && a.MainOffset.x == b.MainOffset.x && a.MainOffset.y == b.MainOffset.y
            && a.PaletteScale.x == b.PaletteScale.x && a.PaletteScale.y == b.PaletteScale.y
            && a.PaletteOffset.x == b.PaletteOffset.x && a.PaletteOffset.y == b.PaletteOffset.y
            && a.Atlas.x == b.Atlas.x && a.Atlas.y == b.Atlas.y && a.Atlas.z == b.Atlas.z && a.Atlas.w == b.Atlas.w
            && a.Floats.SequenceEqual(b.Floats)
            && Enumerable.Range(0, 3).All(i => a.Colors[i].r == b.Colors[i].r && a.Colors[i].g == b.Colors[i].g
                && a.Colors[i].b == b.Colors[i].b && a.Colors[i].a == b.Colors[i].a);
    }
    private static bool RejectMaterial(byte[] data, int offset = 0)
    {
        try
        {
            WireState value;
            return !BashelliskDeathWire.ValidMaterial(data, offset)
                && !BashelliskDeathWire.ReadMaterial(data, offset, out value) && value == null;
        }
        catch { return false; }
    }
    private static void CorruptInt(byte[] data, int offset, int value)
    { Array.Copy(BitConverter.GetBytes(value), 0, data, offset, 4); }
    private static bool RejectMaterialState(WireState value)
    {
        byte[] data = Enumerable.Repeat((byte)173, BashelliskDeathWire.MaterialSize).ToArray();
        var destination = MaterialState(0);
        try
        {
            return !BashelliskDeathWire.ValidMaterial(value)
                && !BashelliskDeathWire.WriteMaterial(value, data, 0) && data.All(b => b == 173)
                && !BashelliskDeathMaterials.FromWire(value, destination) && Same(destination, MaterialState(0));
        }
        catch { return false; }
    }
    private static void WireCases()
    {
        MaterialFrameCases();
        Check(BashelliskDeathWire.MaterialSize == 160 && BashelliskDeathWire.MaterialValues == 34,
            "material exact layout");
        Check(MaterialBytes().Take(24).SequenceEqual(new byte[] {
            255,255,0,22, 0,0,0,128, 0,128,255,255, 153,9,0,0, 85,0,1,0, 0,0,0,0 }),
            "material canonical little endian header");
        for (byte kind = 0; kind < 3; kind++)
        {
            State source = MaterialState(kind);
            WireState wire = WireStateFor(kind);
            byte[] data = Enumerable.Repeat((byte)173, 170).ToArray();
            Check(wire != null && BashelliskDeathWire.WriteMaterial(wire, data, 5), "material encode " + kind);
            Check(data.Take(5).Concat(data.Skip(165)).All(b => b == 173), "material slice " + kind);
            Check(data.Skip(24).Take(5).All(b => b == 0), "material reserved cleared " + kind);
            WireState received;
            Check(BashelliskDeathWire.ReadMaterial(data, 5, out received)
                && received.MaterialId == 65535 && received.Kind == kind && received.Layer == 22
                && received.SortingLayer == int.MinValue && received.SortingOrder == -32768
                && received.Queue == 2457 && received.Keywords == source.Keywords && received.IgnoreTilt,
                "material headers " + kind);
            State restored = new State();
            Check(BashelliskDeathMaterials.FromWire(received, restored) && Same(source, restored),
                "material values " + kind);
            var f = new Fixture();
            using (var view = f.Module())
            {
                Check(view.Apply(restored), "material replay " + kind);
                var captured = new State();
                Check(view.Capture(view.Owned, captured) && Same(source, captured), "material GPU input " + kind);
            }
            if (received != null) received.Values[0] = 555;
            Check(source.MainScale.x == -2 && restored.MainScale.x == -2 && wire != null && wire.Values[0] == -2,
                "material independent storage " + kind);
        }
        // Distinct local collections/textures on the two peers, identical admitted table index.
        for (byte kind = 0; kind < 3; kind++)
        {
            var host = new BindingFixture(); var client = new BindingFixture();
            using (var capture = host.Bind(1))
            using (var replay = client.Bind(1))
            {
                var input = host.Sprite(1, kind); var sampled = new State();
                bool captured = capture.Capture(input, sampled);
                WireState wire = BashelliskDeathMaterials.ToWire(sampled, 1, 21, 777, 32767, false);
                byte[] data = new byte[160]; WireState decoded;
                bool encoded = BashelliskDeathWire.WriteMaterial(wire, data, 0);
                bool read = BashelliskDeathWire.ReadMaterial(data, 0, out decoded);
                var state = new State();
                bool converted = BashelliskDeathMaterials.FromWire(decoded, state);
                Check(captured && encoded && read && converted && replay.Apply(1, state)
                    && replay.Owned != null && replay.Owned.mainTexture == client.platform.materialInsts[1].mainTexture
                    && replay.Owned.mainTexture != host.platform.materialInsts[1].mainTexture
                    && decoded != null && decoded.MaterialId == 1 && !decoded.IgnoreTilt && decoded.SortingOrder == 32767
                    && decoded.SortingLayer == 777 && decoded.Layer == 21,
                    "material cross peer binding " + kind);
            }
        }
        foreach (int bits in new[] { 0, int.MinValue, 1, -2147483647, 0x7f7fffff, unchecked((int)0xff7fffff) })
        {
            WireState wire = WireStateFor();
            if (wire != null) for (int i = 0; i < wire.Values.Length; i++)
                if (i < 8 || i >= 12) wire.Values[i] = BitConverter.ToSingle(BitConverter.GetBytes(bits), 0);
            byte[] data = new byte[160]; WireState received;
            bool write = BashelliskDeathWire.WriteMaterial(wire, data, 0);
            bool read = BashelliskDeathWire.ReadMaterial(data, 0, out received);
            var converted = new State();
            bool convert = BashelliskDeathMaterials.FromWire(received, converted);
            WireState again = BashelliskDeathMaterials.ToWire(converted, 65535, 22, int.MinValue, -32768, true);
            Check(write && read && convert && again != null && Enumerable.Range(0, 34).All(i =>
                (i >= 8 && i < 12) || BitConverter.ToInt32(BitConverter.GetBytes(again.Values[i]), 0) == bits),
                "material lossless bits " + bits);
        }
        for (int size = 0; size < 160; size++)
            Check(RejectMaterial(new byte[size]), "material truncated " + size);
        Check(RejectMaterial(null), "material null bytes");
        foreach (int offset in new[] { -1, int.MinValue, int.MaxValue, 1 })
        {
            Check(RejectMaterial(MaterialBytes(), offset), "material read range " + offset);
            byte[] data = Enumerable.Repeat((byte)173, 160).ToArray();
            bool rejected;
            try { rejected = !BashelliskDeathWire.WriteMaterial(WireStateFor(), data, offset) && data.All(b => b == 173); }
            catch { rejected = false; }
            Check(rejected, "material write range " + offset);
        }
        for (int i = 19; i < 24; i++)
        {
            byte[] data = MaterialBytes(); data[i] = 1;
            Check(RejectMaterial(data), "material reserved " + i);
        }
        for (int i = 0; i < 15; i++)
        {
            byte[] data = MaterialBytes();
            // Kind 3 is the admitted VFX cutout schema (#347); 4 is the first invalid kind.
            if (i == 0) { Array.Clear(data, 0, data.Length); data[2] = 4; }
            if (i == 1) data[3] = 32;
            if (i == 2) CorruptInt(data, 8, -32769);
            if (i == 3) CorruptInt(data, 8, 32768);
            if (i == 4) CorruptInt(data, 12, -2);
            if (i == 5) CorruptInt(data, 12, 5001);
            if (i == 6) data[17] = 4;
            if (i == 7) data[16] = 3;
            if (i == 8) data[17] = 1;
            if (i == 9) data[18] = 2;
            if (i == 10) { data = MaterialBytes(1); data[17] = 3; }
            if (i == 11) { data = MaterialBytes(1); data[16] = 1; }
            if (i == 12) { data = MaterialBytes(2); data[16] = 1; }
            if (i == 13) { data = MaterialBytes(2); data[17] = 1; }
            if (i == 14) { Array.Clear(data, 0, data.Length); data[2] = 255; }
            Check(RejectMaterial(data), "material bad header " + i);
        }
        for (int i = 0; i < 34; i++)
        {
            foreach (int bits in new[] { 0x7fc01234, 0x7f800000, unchecked((int)0xff800000) })
            {
                byte[] data = MaterialBytes(); CorruptInt(data, 24 + i * 4, bits);
                Check(RejectMaterial(data), "material nonfinite " + i);
                WireState wire = WireStateFor();
                if (wire != null) wire.Values[i] = BitConverter.ToSingle(BitConverter.GetBytes(bits), 0);
                Check(RejectMaterialState(wire), "material atomic nonfinite " + i);
            }
        }
        for (byte kind = 0; kind < 3; kind++)
            for (int i = 0; i < 34; i++)
            {
                bool unused = i >= 4 && i < 8 && kind != 0 || i >= 8 && i < 12 && kind != 1
                    || i >= 12 && i < 22 && i - 12 >= (kind == 0 ? 10 : kind == 1 ? 4 : 2)
                    || i >= 26 && kind != 0;
                if (!unused) continue;
                byte[] data = MaterialBytes(kind); CorruptInt(data, 24 + i * 4, BitConverter.ToInt32(BitConverter.GetBytes(1f), 0));
                Check(RejectMaterial(data), "material padding " + kind + " " + i);
            }
        for (int i = 0; i < 9; i++)
        {
            WireState wire = WireStateFor();
            if (wire != null)
            {
                // Kind 3 is the admitted VFX cutout schema (#347); 4 is the first invalid kind.
                if (i == 0) { wire.Kind = 4; wire.Keywords = 0; Array.Clear(wire.Values, 0, 34); }
                if (i == 1) wire.Layer = 32;
                if (i == 2) wire.SortingOrder = -32769;
                if (i == 3) wire.SortingOrder = 32768;
                if (i == 4) wire.Queue = -2;
                if (i == 5) wire.Queue = 5001;
                if (i == 6) wire.Keywords = 1024;
                if (i == 7) wire.Keywords = 3;
                if (i == 8) wire.Keywords = 256;
            }
            Check(RejectMaterialState(wire), "material atomic header " + i);
        }
        Check(RejectMaterialState(null), "material null state");
        Check(!BashelliskDeathMaterials.FromWire(WireStateFor(), null), "material null target");
        foreach (int layer in new[] { -256, -1, 32, 256 })
            Check(BashelliskDeathMaterials.ToWire(MaterialState(0), 0, layer, 0, 0, false) == null,
                "material bridge layer " + layer);
        foreach (int order in new[] { int.MinValue, -32769, 32768, int.MaxValue })
            Check(BashelliskDeathMaterials.ToWire(MaterialState(0), 0, 0, 0, order, false) == null,
                "material bridge order " + order);
        foreach (int queue in new[] { -1, 0, 5000 })
        {
            State state = MaterialState(0); state.Queue = queue;
            Check(BashelliskDeathMaterials.ToWire(state, 0, 31, int.MaxValue, 0, false) != null,
                "material allowed boundary " + queue);
        }
    }

    private static BashelliskDeathWire.Frame MaterialFrame(int count, uint sequence = 1)
    {
        var frame = new BashelliskDeathWire.Frame { Enemy = 65535, Sequence = sequence,
            Parts = new BashelliskDeathWire.Part[count] };
        for (int i = 0; i < count; i++)
            frame.Parts[i] = new BashelliskDeathWire.Part { Id = (ushort)(300 + i), Collection = 7,
                Sprite = (ushort)i, X = i, ScaleX = -1, A = 255, Flags = 25,
                Material = WireStateFor((byte)(i % 3)) };
        return frame;
    }
    private static BashelliskDeathWire.Frame AssembleMaterials(byte[][] packets)
    {
        if (packets == null) return null;
        var assembler = new BashelliskDeathWire.Assembler(65535);
        BashelliskDeathWire.Frame result = null;
        for (int i = packets.Length - 1; i >= 0; i--)
            result = assembler.Accept(packets[i], WireProtocol.Revision);
        return result;
    }
    private static bool RejectMaterialFrame(byte[] packet)
    {
        try { return !BashelliskDeathWire.Valid(packet, WireProtocol.Revision)
            && new BashelliskDeathWire.Assembler(65535).Accept(packet, WireProtocol.Revision) == null; }
        catch { return false; }
    }
    private static void MaterialFrameCases()
    {
        MaterialFrameConflictCases();
        byte revision = WireProtocol.Revision;
        const int at = 20, descriptor = 100;
        Check(BashelliskDeathWire.MaterialRecordSize == 240 && BashelliskDeathWire.MaterialPerPacket == 4,
            "frame material layout");
        foreach (int count in new[] { 0, 1, 4, 5, 14, 15, 255 })
        {
            var frame = MaterialFrame(count);
            byte[][] packets = BashelliskDeathWire.Encode(frame, revision);
            Check(packets != null && packets.Length == Math.Max(1, (count + 3) / 4),
                "frame material canonical chunks " + count);
            var assembler = new BashelliskDeathWire.Assembler(65535);
            BashelliskDeathWire.Frame result = null;
            if (packets != null)
                for (int i = packets.Length - 1; i >= 0; i--)
                {
                    Check(packets[i].Length <= WireProtocol.MaxInnerPayload
                        && packets[i][19] == (count == 0 ? 0 : 1)
                        && BashelliskDeathWire.Valid(packets[i], revision), "frame material bounded packet");
                    result = assembler.Accept(packets[i], revision);
                    if (i != 0) Check(result == null, "frame material atomic assembly");
                }
            Check(result != null && result.Parts.Length == count && !result.Ended
                && Enumerable.Range(0, count).All(i => result.Parts[i].Id == 300 + i
                    && result.Parts[i].Sprite == i && result.Parts[i].X == i
                    && result.Parts[i].ScaleX == -1 && result.Parts[i].Flags == 25
                    && result.Parts[i].Material != null
                    && result.Parts[i].Material.Kind == i % 3
                    && result.Parts[i].Material.MaterialId == 65535
                    && result.Parts[i].Material.SortingLayer == int.MinValue
                    && result.Parts[i].Material.SortingOrder == -32768
                    && result.Parts[i].Material.Values.SequenceEqual(frame.Parts[i].Material.Values)),
                "frame material complete exact state " + count);
            if (packets != null) Check(assembler.Accept(packets[0], revision) == null,
                "frame material duplicate rejected");
        }
        var mixed = MaterialFrame(5);
        mixed.Parts[1].Material = null;
        mixed.Parts[2] = new BashelliskDeathWire.Part { Id = 302, Collection = 10,
            Kind = BashelliskDeathWire.KindParticle, Age = 1.5f, Seed = 0xffffffff, AngleX = 180, ScaleZ = 2 };
        mixed.Parts[3].Kind = BashelliskDeathWire.KindClippedSprite;
        mixed.Parts[3].ClipLeft = .2f; mixed.Parts[3].ClipRight = .8f;
        var mixedRound = AssembleMaterials(BashelliskDeathWire.Encode(mixed, revision));
        Check(mixedRound != null && mixedRound.Parts[1].Material == null
            && mixedRound.Parts[2].Material == null && mixedRound.Parts[2].Seed == 0xffffffff
            && mixedRound.Parts[2].Age == 1.5f && mixedRound.Parts[2].AngleX == 180
            && mixedRound.Parts[2].ScaleZ == 2 && mixedRound.Parts[3].ClipLeft == .2f
            && mixedRound.Parts[3].ClipRight == .8f && mixedRound.Parts[3].Material != null,
            "frame mixed sprite particle clipped contract");
        var particle = MaterialFrame(1);
        particle.Parts[0].Kind = BashelliskDeathWire.KindParticle;
        particle.Parts[0].Sprite = 0;
        Check(BashelliskDeathWire.Encode(particle, revision) == null, "frame particle material rejected");
        var invalid = MaterialFrame(5); invalid.Parts[4].Material.Values[0] = float.NaN;
        Check(BashelliskDeathWire.Encode(invalid, revision) == null, "frame invalid late material rejected");

        byte[] good = BashelliskDeathWire.Encode(MaterialFrame(1), revision)[0];
        Check(good.Length == 260 && good[at + 6] == 1 && good[at + 7] == 0
            && good.Skip(descriptor).SequenceEqual(MaterialBytes()), "frame material exact descriptor slice");
        for (int i = 0; i < 34; i++)
        {
            byte[] bad = (byte[])good.Clone(); CorruptInt(bad, descriptor + 24 + i * 4, 0x7fc00000);
            Check(RejectMaterialFrame(bad), "frame material finite validation " + i);
        }
        foreach (int size in new[] { 19, 20, 99, 100, 259, 261 })
        {
            byte[] bad = new byte[size]; Array.Copy(good, bad, Math.Min(size, good.Length));
            Check(RejectMaterialFrame(bad), "frame material exact size " + size);
        }
        foreach (int offset in new[] { 19, at + 6, at + 7, descriptor + 19, descriptor + 23 })
        {
            byte[] bad = (byte[])good.Clone(); bad[offset] = 2;
            Check(RejectMaterialFrame(bad), "frame material discriminator reserved " + offset);
        }
        byte[] noMarker = (byte[])good.Clone(); noMarker[at + 6] = 0;
        Check(RejectMaterialFrame(noMarker), "frame absent descriptor is zero");
        byte[] wrongKind = (byte[])good.Clone(); wrongKind[at + 3] = BashelliskDeathWire.KindParticle;
        Array.Clear(wrongKind, at + 36, 12);
        Check(RejectMaterialFrame(wrongKind), "frame received particle material rejected");
        byte[] oldShape = new byte[100]; Array.Copy(good, oldShape, oldShape.Length); oldShape[19] = 0;
        Check(RejectMaterialFrame(oldShape), "frame authored format rejects material marker");
        byte[] oldRevision = (byte[])good.Clone(); oldRevision[18] = unchecked((byte)(revision - 1));
        Check(RejectMaterialFrame(oldRevision), "frame previous revision rejected");
        foreach (int bits in new[] { int.MinValue, 1, unchecked((int)0xff7fffff) })
        {
            var exact = MaterialFrame(1); exact.Parts[0].Material.Values[0] = BitConverter.ToSingle(BitConverter.GetBytes(bits), 0);
            var round = AssembleMaterials(BashelliskDeathWire.Encode(exact, revision));
            Check(round != null && round.Parts[0].Material != null
                && BitConverter.ToInt32(BitConverter.GetBytes(round.Parts[0].Material.Values[0]), 0) == bits,
                "frame material exact float bits " + bits);
        }
        for (byte kind = 0; kind < 3; kind++)
        {
            var host = new BindingFixture(); var client = new BindingFixture();
            using (var capture = host.Bind(1))
            using (var replay = client.Bind(1))
            {
                var state = new State();
                bool captured = capture.Capture(host.Sprite(1, kind), state);
                var frame = MaterialFrame(1);
                frame.Parts[0].Material = BashelliskDeathMaterials.ToWire(state, 1, 21, 987, 12, false);
                var round = AssembleMaterials(BashelliskDeathWire.Encode(frame, revision));
                var restored = new State();
                bool converted = round != null && BashelliskDeathMaterials.FromWire(round.Parts[0].Material, restored);
                Check(captured && converted && Same(state, restored) && replay.Apply(1, restored)
                    && replay.Owned.mainTexture == client.platform.materialInsts[1].mainTexture
                    && replay.Owned.mainTexture != host.platform.materialInsts[1].mainTexture
                    && round.Parts[0].Material.Layer == 21 && round.Parts[0].Material.SortingLayer == 987,
                    "frame cross peer material replay " + kind);
            }
        }
        byte[][] owned = BashelliskDeathWire.Encode(MaterialFrame(5), revision);
        var retained = new BashelliskDeathWire.Assembler(65535);
        Check(retained.Accept(owned[0], revision) == null, "frame material ingress pending");
        owned[0][descriptor + 24] ^= 127;
        var retainedFrame = retained.Accept(owned[1], revision);
        Check(retainedFrame != null && retainedFrame.Parts[0].Material != null
            && retainedFrame.Parts[0].Material.Values[0] == -2, "frame material ingress owned");
        var end = new BashelliskDeathWire.Frame { Enemy = 65535, Sequence = 2,
            Ended = true, Parts = new BashelliskDeathWire.Part[0] };
        var ended = retained.Accept(BashelliskDeathWire.Encode(end, revision)[0], revision);
        Check(ended != null && ended.Ended && retained.Accept(
            BashelliskDeathWire.Encode(MaterialFrame(1, 3), revision)[0], revision) == null,
            "frame material terminal cannot reopen");
    }

    private static void MaterialFrameConflictCases()
    {
        byte revision = WireProtocol.Revision;
        foreach (int slot in new[] { 0, 1 })
        {
            var a = MaterialFrame(5, 11);
            var b = MaterialFrame(5, 11);
            b.Parts[0].Material.Values[0] = 17;
            b.Parts[4].Material.Values[0] = 37;
            byte[][] first = BashelliskDeathWire.Encode(a, revision);
            byte[][] other = BashelliskDeathWire.Encode(b, revision);
            var assembler = new BashelliskDeathWire.Assembler(65535);
            Check(assembler.Accept(first[slot], revision) == null, "frame conflict first pending " + slot);
            Check(assembler.Accept(other[slot], revision) == null, "frame conflict duplicate rejected " + slot);
            Check(assembler.Accept(other[1 - slot], revision) == null, "frame conflict no hybrid " + slot);
            Check(assembler.Accept(first[1 - slot], revision) == null
                && assembler.Accept(first[slot], revision) == null, "frame conflict cannot reopen " + slot);
            bool replayRejected = true;
            foreach (byte[] packet in first) replayRejected &= assembler.Accept(packet, revision) == null;
            Check(replayRejected, "frame conflict cannot reopen complete retry " + slot);
            Check(assembler.Accept(BashelliskDeathWire.Encode(MaterialFrame(1, 10), revision)[0], revision) == null,
                "frame conflict older rejected " + slot);
            var fresh = assembler.Accept(BashelliskDeathWire.Encode(MaterialFrame(1, 12), revision)[0], revision);
            Check(fresh != null && fresh.Sequence == 12 && fresh.Parts[0].Material.Values[0] == -2,
                "frame conflict newer recovers " + slot);

            assembler = new BashelliskDeathWire.Assembler(65535);
            Check(assembler.Accept(first[slot], revision) == null
                && assembler.Accept((byte[])first[slot].Clone(), revision) == null,
                "frame identical duplicate pending " + slot);
            var exact = assembler.Accept(first[1 - slot], revision);
            Check(exact != null && exact.Parts.Length == 5 && exact.Parts[0].Material.Values[0] == -2
                && exact.Parts[4].Material.Values[0] == -2, "frame identical duplicate completes " + slot);
        }
        for (int variant = 0; variant < 4; variant++)
        {
            var a = MaterialFrame(15, 21);
            var b = MaterialFrame(variant < 2 ? 16 : 15, 21);
            if (variant >= 2) foreach (var part in b.Parts) part.Material = null;
            byte[][] first = BashelliskDeathWire.Encode(a, revision);
            byte[][] other = BashelliskDeathWire.Encode(b, revision);
            if (variant % 2 != 0) { var swap = first; first = other; other = swap; }
            var assembler = new BashelliskDeathWire.Assembler(65535);
            Check(assembler.Accept(first[0], revision) == null
                && assembler.Accept(other[0], revision) == null, "frame header conflict pending " + variant);
            bool rejected = true;
            for (int i = first.Length - 1; i >= 0; i--)
                rejected &= assembler.Accept(first[i], revision) == null;
            for (int i = other.Length - 1; i >= 0; i--)
                rejected &= assembler.Accept(other[i], revision) == null;
            Check(rejected, "frame header conflict quarantined " + variant);
            Check(assembler.Accept(BashelliskDeathWire.Encode(MaterialFrame(1, 22), revision)[0], revision) != null,
                "frame header conflict newer recovers " + variant);
        }
        byte[][] valid = BashelliskDeathWire.Encode(MaterialFrame(5, 31), revision);
        var isolated = new BashelliskDeathWire.Assembler(65535);
        Check(isolated.Accept(valid[0], revision) == null, "frame isolation pending");
        var foreign = MaterialFrame(5, 31); foreign.Enemy = 1; foreign.Parts[0].Material.Values[0] = 37;
        Check(isolated.Accept(BashelliskDeathWire.Encode(foreign, revision)[0], revision) == null,
            "frame foreign owner rejected");
        byte[] invalid = (byte[])valid[0].Clone(); invalid[27] = 1;
        Check(isolated.Accept(invalid, revision) == null, "frame invalid duplicate rejected");
        Check(isolated.Accept(valid[1], revision) != null, "frame unrelated rejection does not poison");

        var lossy = new BashelliskDeathWire.Assembler(65535);
        byte[][] lost = BashelliskDeathWire.Encode(MaterialFrame(15, 41), revision);
        Check(lossy.Accept(lost[0], revision) == null && lossy.Accept(lost[2], revision) == null
            && lossy.Accept(lost[3], revision) == null, "frame loss never publishes partial");
        var newer = lossy.Accept(BashelliskDeathWire.Encode(MaterialFrame(1, 42), revision)[0], revision);
        Check(newer != null && newer.Sequence == 42 && lossy.Accept(lost[1], revision) == null,
            "frame loss newer snapshot supersedes");

        var wrapping = new BashelliskDeathWire.Assembler(65535);
        foreach (uint sequence in new[] { 1u, 0x7fffffffu, 0xfffffffeu })
            Check(wrapping.Accept(BashelliskDeathWire.Encode(MaterialFrame(1, sequence), revision)[0], revision) != null,
                "frame wrap advance " + sequence);
        byte[][] beforeWrap = BashelliskDeathWire.Encode(MaterialFrame(5, uint.MaxValue), revision);
        byte[] conflict = (byte[])beforeWrap[0].Clone();
        CorruptInt(conflict, 124, BitConverter.ToInt32(BitConverter.GetBytes(17f), 0));
        Check(wrapping.Accept(beforeWrap[0], revision) == null && wrapping.Accept(conflict, revision) == null
            && wrapping.Accept(beforeWrap[1], revision) == null, "frame wrap conflict quarantined");
        var wrapped = wrapping.Accept(BashelliskDeathWire.Encode(MaterialFrame(1, 1), revision)[0], revision);
        Check(wrapped != null && wrapped.Sequence == 1
            && wrapping.Accept(beforeWrap[0], revision) == null, "frame wrap newer recovers");
    }
}
