using System;
using EtgMultiplayer;

public static class MimicBeamWireTests
{
    private static int checks, failures;
    private static void Check(bool ok, string name)
    {
        checks++;
        if (!ok) { failures++; Console.WriteLine("FAIL " + name); }
    }
    // A native-shaped tiled strip: four vertices per quad, nonuniform UVs (the first
    // tile carries the `shelleton_beam_flare` window) and the 0,1,2 / 2,3,0 quad
    // triangulation the native BasicBeamController emits.
    private static MimicBeamWire.Frame Frame(ushort id, uint sequence, bool visible, int quads)
    {
        MimicBeamWire.Frame frame = new MimicBeamWire.Frame { EnemyId = id, Sequence = sequence,
            Flags = visible ? MimicBeamWire.Visible : (byte)0, Collection = visible ? 1234u : 0u,
            SpriteId = 79, X = -1.25f, Y = 0.75f, Z = -0.25f, Radius = 12.5f,
            ScaleX = 1.5f, ScaleY = -1f, ScaleZ = 1f, Layer = 9,
            SortingLayerName = "Foreground", SortingOrder = -3,
            ColorR = 1, ColorG = 128, ColorB = 254, ColorA = 200 };
        if (!visible) { frame.Vertices = new MimicBeamVertex[0]; frame.Indices = new ushort[0]; return frame; }
        MimicBeamVertex[] vertices = new MimicBeamVertex[quads * 4];
        ushort[] indices = new ushort[quads * 6];
        for (int q = 0; q < quads; q++)
        {
            float x0 = q * 4f, x1 = x0 + 4f;
            // The flare window sits only on the first tile; the rest step evenly.
            float u0 = q == 0 ? 0.125f : 0.25f + (q % 16) * 0.02f;
            float u1 = q == 0 ? 0.375f : u0 + 0.25f;
            int v = q * 4;
            vertices[v + 0] = new MimicBeamVertex { X = x0, Y = 0f, Z = 0f, U = u0, V = 0.5f, R = 10, G = 20, B = 30, A = 40 };
            vertices[v + 1] = new MimicBeamVertex { X = x1, Y = 0f, Z = 0f, U = u1, V = 0.5f, R = 10, G = 20, B = 30, A = 40 };
            vertices[v + 2] = new MimicBeamVertex { X = x1, Y = 1f, Z = 0f, U = u1, V = 0.75f, R = 10, G = 20, B = 30, A = 40 };
            vertices[v + 3] = new MimicBeamVertex { X = x0, Y = 1f, Z = 0f, U = u0, V = 0.75f, R = 10, G = 20, B = 30, A = 40 };
            indices[q * 6 + 0] = (ushort)(v + 0); indices[q * 6 + 1] = (ushort)(v + 1); indices[q * 6 + 2] = (ushort)(v + 2);
            indices[q * 6 + 3] = (ushort)(v + 2); indices[q * 6 + 4] = (ushort)(v + 3); indices[q * 6 + 5] = (ushort)(v + 0);
        }
        frame.Vertices = vertices; frame.Indices = indices;
        return frame;
    }
    private static void FloatAt(byte[] packet, int offset, float value)
    {
        Array.Copy(BitConverter.GetBytes(value), 0, packet, offset, 4);
    }
    private static bool Draw(MimicBeamWire.Frame frame, float received, float now)
    {
        return MimicBeamWire.CanDraw(frame, received, now, true, false, true);
    }
    private static void CapacityChecks(byte revision)
    {
        foreach (var sizes in new[] { new[] { 100, 102 }, new[] { 100, 6 }, new[] { 4, 1536 },
            new[] { 1024, 6 }, new[] { 44, 66 }, new[] { 44, 69 }, new[] { 48, 66 },
            new[] { 100, 204 }, new[] { 200, 204 }, new[] { 400, 306 }, new[] { 100, 402 } })
        {
            var frame = Frame(7, 20, true, 1);
            Array.Resize(ref frame.Vertices, sizes[0]); Array.Resize(ref frame.Indices, sizes[1]);
            for (int i = 4; i < sizes[0]; i++)
                frame.Vertices[i] = new MimicBeamVertex { X = i / 64f, U = .5f, V = .25f, NZ = -1, A = 99 };
            frame.Indices[sizes[1] - 1] = (ushort)(sizes[0] - 1);
            string label = sizes[0] + "/" + sizes[1];
            Check(MimicBeamWire.ValidFrame(frame), "independent capacities valid " + label);
            int chunks = Math.Max((sizes[0] + 43) / 44, (sizes[1] + 65) / 66);
            Check(MimicBeamWire.FragmentCount(frame) == chunks, "independent capacities chunk count " + label);
            var target = Frame(7, 20, true, 1);
            target.Vertices = new MimicBeamVertex[sizes[0]]; target.Indices = new ushort[sizes[1]];
            bool all = true, bounded = true, slices = true;
            for (int chunk = chunks - 1; chunk >= 0; chunk--)
            {
                byte[] packet = MimicBeamWire.Encode(frame, revision, chunk);
                int sv, vc, si, ic; MimicBeamWire.Frame decoded;
                bool ok = MimicBeamWire.ValidFragment(packet, revision)
                    && MimicBeamWire.TryRead(packet, revision, out decoded)
                    && MimicBeamWire.ReadInto(packet, revision, target, out sv, out vc, out si, out ic);
                all &= ok;
                bounded &= packet != null && packet.Length <= WireProtocol.MaxInnerPayload;
                if (packet == null) { slices = false; continue; }
                int expectedV = Math.Min(chunk * 44, sizes[0]), expectedI = Math.Min(chunk * 66, sizes[1]);
                slices &= BitConverter.ToUInt16(packet, 86) == expectedV
                    && BitConverter.ToUInt16(packet, 88) == expectedI
                    && BitConverter.ToUInt16(packet, 90) == Math.Min(44, sizes[0] - expectedV)
                    && BitConverter.ToUInt16(packet, 92) == Math.Min(66, sizes[1] - expectedI);
            }
            Check(all && bounded && slices, "independent capacities reverse slices " + label);
            bool equal = true;
            for (int i = 0; i < sizes[0]; i++)
                equal &= Math.Abs(target.Vertices[i].X - frame.Vertices[i].X) < .02f
                    && Math.Abs(target.Vertices[i].U - frame.Vertices[i].U) < .0001f
                    && target.Vertices[i].NZ == frame.Vertices[i].NZ
                    && target.Vertices[i].A == frame.Vertices[i].A;
            for (int i = 0; i < sizes[1]; i++) equal &= target.Indices[i] == frame.Indices[i];
            Check(equal, "independent capacities all data retained " + label);
            Check(MimicBeamWire.Encode(frame, revision, chunks) == null,
                "independent capacities extra fragment rejected " + label);
        }
        var invalid = Frame(7, 20, true, 1);
        foreach (int length in new[] { 0, 3, 5, 1539 })
        {
            invalid.Indices = new ushort[length];
            Check(!MimicBeamWire.ValidFrame(invalid), "independent invalid index capacity " + length);
        }
        foreach (int side in new[] { 0, 1 })
        {
            var frame = Frame(7, 20, true, 1);
            Array.Resize(ref frame.Vertices, side == 0 ? 100 : 4);
            Array.Resize(ref frame.Indices, side == 0 ? 6 : 150);
            byte[] packet = MimicBeamWire.Encode(frame, revision, 2);
            foreach (int offset in new[] { 7, 80, 82, 84, 86, 88, 90, 92, 94 })
            {
                byte[] bad = packet == null ? null : (byte[])packet.Clone();
                if (bad != null) bad[offset] ^= 1;
                Check(packet != null && !MimicBeamWire.ValidFragment(bad, revision),
                    "independent malformed slice " + side + "/" + offset);
            }
            byte[] badIndex = MimicBeamWire.Encode(frame, revision, 0);
            if (badIndex != null)
            {
                int at = MimicBeamWire.HeaderSize + BitConverter.ToUInt16(badIndex, 90) * MimicBeamWire.VertexSize;
                badIndex[at] = 255; badIndex[at + 1] = 255;
            }
            Check(badIndex != null && !MimicBeamWire.ValidFragment(badIndex, revision),
                "independent index bounds retained " + side);
        }
    }
    private static void DirectSliceChecks(byte revision)
    {
        MimicBeamWire.Frame source = Frame(7, 10, true, MimicBeamWire.MaxVertices / 4);
        for (int i = 0; i < source.Vertices.Length; i++) source.Vertices[i].X = i / 64f;
        byte[] packet = MimicBeamWire.Encode(source, revision, 1);
        MimicBeamWire.Frame target = MimicBeamWire.HeaderOnly(packet);
        target.Vertices = new MimicBeamVertex[source.Vertices.Length];
        target.Indices = new ushort[source.Indices.Length];
        for (int i = 0; i < target.Vertices.Length; i++) target.Vertices[i].X = -99;
        for (int i = 0; i < target.Indices.Length; i++) target.Indices[i] = ushort.MaxValue;
        int sv, vc, si, ic;
        byte[] bad = (byte[])packet.Clone();
        bad[bad.Length - 2] = 255; bad[bad.Length - 1] = 255;
        Check(!MimicBeamWire.ValidFragment(bad, revision), "bad final index rejected before pending allocation");
        Check(!MimicBeamWire.ReadInto(bad, revision, target, out sv, out vc, out si, out ic),
            "bad final index rejected before slice write");
        bool untouched = true;
        for (int i = 0; i < target.Vertices.Length; i++) untouched &= target.Vertices[i].X == -99;
        for (int i = 0; i < target.Indices.Length; i++) untouched &= target.Indices[i] == ushort.MaxValue;
        Check(untouched, "malformed fragment leaves entire destination unchanged");
        MimicBeamVertex[] vertices = target.Vertices;
        ushort[] indices = target.Indices;
        Check(MimicBeamWire.ReadInto(packet, revision, target, out sv, out vc, out si, out ic)
            && Object.ReferenceEquals(vertices, target.Vertices) && Object.ReferenceEquals(indices, target.Indices)
            && target.Vertices[sv].X == source.Vertices[sv].X
            && target.Vertices[sv - 1].X == -99 && target.Vertices[sv + vc].X == -99
            && target.Indices[si] == source.Indices[si] && target.Indices[si - 1] == ushort.MaxValue
            && target.Indices[si + ic] == ushort.MaxValue, "direct decoder writes only assigned slice");
        target.Vertices = new MimicBeamVertex[4];
        bool sizeRejected = false;
        try { sizeRejected = !MimicBeamWire.ReadInto(packet, revision, target, out sv, out vc, out si, out ic); }
        catch (Exception) { }
        Check(sizeRejected, "direct decoder rejects mismatched destination size");
        target.Vertices = vertices;
        Check(MimicBeamWire.MatchesSlice(packet, revision, target), "identical decoded slice matches");
        for (int i = 0; i < 22; i++)
        {
            byte[] different = (byte[])packet.Clone();
            int offset = i < 20 ? MimicBeamWire.HeaderSize + i
                : MimicBeamWire.HeaderSize + MimicBeamWire.ChunkVertices * MimicBeamWire.VertexSize + i - 20;
            different[offset] ^= 1;
            Check(!MimicBeamWire.MatchesSlice(different, revision, target)
                && MimicBeamWire.MatchesSlice(packet, revision, target),
                "slice comparison is complete and read only " + i);
        }
        Check(!MimicBeamWire.MatchesSlice(bad, revision, target)
            && MimicBeamWire.MatchesSlice(packet, revision, target), "invalid comparison leaves slice intact");
        byte[] cease = MimicBeamWire.Encode(Frame(7, 11, false, 0), revision, 0);
        var empty = MimicBeamWire.HeaderOnly(cease);
        Check(MimicBeamWire.ReadInto(cease, revision, empty, out sv, out vc, out si, out ic),
            "direct decoder accepts header-only cease");
        empty.Vertices = new MimicBeamVertex[4];
        Check(!MimicBeamWire.ReadInto(cease, revision, empty, out sv, out vc, out si, out ic),
            "direct decoder rejects cease destination with geometry");
        var method = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
        Check(method != null, "managed allocation counter available");
        if (method == null) return;
        var allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), method);
        for (int i = 0; i < 100; i++)
            MimicBeamWire.ReadInto(packet, revision, target, out sv, out vc, out si, out ic);
        long before = allocated();
        for (int i = 0; i < 100; i++)
            MimicBeamWire.ReadInto(packet, revision, target, out sv, out vc, out si, out ic);
        long bytes = (allocated() - before) / 100;
        Check(bytes < 4096, "multipart decode avoids full-frame temporary arrays");
        for (int i = 0; i < 100; i++) MimicBeamWire.MatchesSlice(packet, revision, target);
        before = allocated();
        for (int i = 0; i < 100; i++) MimicBeamWire.MatchesSlice(packet, revision, target);
        long comparisonBytes = (allocated() - before) / 100;
        Check(comparisonBytes < 4096, "multipart comparison avoids full-frame temporary arrays");
        Console.WriteLine("MIMIC-BEAM-SLICE-ALLOCATION bytesPerFragment=" + bytes
            + " comparisonBytes=" + comparisonBytes + " totalVertices=" + source.Vertices.Length + " nativeUnityExecution=False");
    }
    public static int Main()
    {
        byte revision = WireProtocol.Revision;
        CapacityChecks(revision);
        DirectSliceChecks(revision);
        // One quad keeps a single-fragment frame; bigger strips exercise multipart.
        MimicBeamWire.Frame input = Frame(0, 1, true, 1);
        byte[] packet = MimicBeamWire.Encode(input, revision, 0);
        Check(packet != null && MimicBeamWire.Valid(packet, revision), "single-fragment visible frame is valid");
        if (packet == null) return 1;
        MimicBeamWire.Frame read;
        MimicBeamWire.TryRead(packet, revision, out read);
        Check(packet.Length == MimicBeamWire.HeaderSize + 4 * MimicBeamWire.VertexSize + 6 * MimicBeamWire.IndexSize
            && packet.Length <= WireProtocol.MaxInnerPayload, "bounded fragment budget");
        Check(MimicBeamWire.Message == 0xBA && MimicBeamWire.Message != EnemyLaserWire.MsgEnemyLaser, "beam owns a distinct message id");
        Check(read.EnemyId == 0 && read.Sequence == 1 && read.Flags == MimicBeamWire.Visible, "roundtrip identity and flags");
        Check(read.SpriteId == 79 && read.Collection == 1234, "roundtrip beam asset identity");
        Check(read.X == -1.25f && read.Y == 0.75f && read.Z == -0.25f && read.Radius == 12.5f, "world pivot and radius unquantized");
        Check(read.Layer == 9 && read.SortingLayerName == "Foreground" && read.SortingOrder == -3, "authored renderer identity roundtrip");
        Check(read.ColorR == 1 && read.ColorG == 128 && read.ColorB == 254 && read.ColorA == 200, "native tint roundtrip");
        // Positions are quantized to 1/64 but UVs to 1/65535; the exact authored UVs
        // (including the flare window) must survive.
        Check(Math.Abs(read.Vertices[0].X - 0f) < 0.02f && Math.Abs(read.Vertices[2].Y - 1f) < 0.02f, "vertex positions retained");
        Check(Math.Abs(read.Vertices[0].U - 0.125f) < 1e-4f && Math.Abs(read.Vertices[1].U - 0.375f) < 1e-4f, "nonuniform first-tile UV window retained");
        Check(read.Vertices[0].R == 10 && read.Vertices[0].A == 40, "per-vertex colour retained");
        Check(read.Indices[0] == 0 && read.Indices[2] == 2 && read.Indices[5] == 0, "exact index buffer retained");
        MimicBeamWire.Frame big = Frame(0, 1, true, 40); // 160 vertices / 240 indices -> multipart
        int chunks = MimicBeamWire.FragmentCount(big);
        Check(chunks == 4, "multipart fragment count");
        Check(MimicBeamWire.Encode(big, revision, chunks) == null, "out of range chunk rejected");

        Guid session = Guid.NewGuid();
        byte[] wrapped = EnvelopeCodec.Write(packet, WireProtocol.ScopeFloor, 7, 13, session, 42);
        WireEnvelope envelope; string error;
        Check(EnvelopeCodec.TryRead(wrapped, wrapped.Length, out envelope, out error)
            && envelope.Floor == 7 && envelope.SessionEpoch == 13 && envelope.WireSessionId == session
            && envelope.OriginBindingId == 42, "world envelope retains floor session and sender binding");
        Check(MimicBeamWire.Valid(MimicBeamWire.Encode(Frame(ushort.MaxValue, 2, true, 1), revision, 0), revision), "full mimic id range");
        Check(!MimicBeamWire.Valid(null, revision), "null packet rejected");
        for (int n = 0; n < packet.Length; n++)
        {
            byte[] shortPacket = new byte[n]; Array.Copy(packet, shortPacket, n);
            Check(!MimicBeamWire.Valid(shortPacket, revision), "truncated packet " + n);
        }
        byte[] longPacket = new byte[packet.Length + 1]; Array.Copy(packet, longPacket, packet.Length);
        Check(!MimicBeamWire.Valid(longPacket, revision), "trailing byte rejected");
        for (int i = 0; i < 4; i++)
        {
            byte[] bad = (byte[])packet.Clone(); bad[i] ^= 1;
            Check(!MimicBeamWire.Valid(bad, revision), "bad magic " + i);
        }
        byte[] changed = (byte[])packet.Clone(); changed[4] ^= 1;
        Check(!MimicBeamWire.Valid(changed, revision), "wrong message type rejected");
        changed = (byte[])packet.Clone(); changed[6] = 1;
        Check(!MimicBeamWire.Valid(changed, revision), "wrong revision rejected");
        changed = (byte[])packet.Clone(); changed[5] |= 0x20;
        Check(!MimicBeamWire.Valid(changed, revision), "unknown flags rejected");
        changed = (byte[])packet.Clone(); Array.Clear(changed, 8, 4);
        Check(!MimicBeamWire.Valid(changed, revision), "zero sequence rejected");
        changed = (byte[])packet.Clone(); Array.Clear(changed, 16, 4);
        Check(!MimicBeamWire.Valid(changed, revision), "visible frame needs a collection");
        changed = (byte[])packet.Clone(); changed[5] = 0;
        Check(MimicBeamWire.Valid(MimicBeamWire.Encode(Frame(0, 3, false, 1), revision, 0), revision),
            "cease frame needs no live resource");
        // A malformed slice (wrong start offset) must be rejected without allocating.
        changed = (byte[])packet.Clone(); changed[86] = 4;
        Check(!MimicBeamWire.ValidFragment(changed, revision), "misaligned vertex start rejected");
        changed = (byte[])packet.Clone(); changed[90] = 8;
        Check(!MimicBeamWire.ValidFragment(changed, revision), "wrong vertex count rejected");
        changed = (byte[])packet.Clone(); changed[7] = 2;
        Check(!MimicBeamWire.ValidFragment(changed, revision), "wrong chunk count rejected");
        // An out-of-range index in the slice must be rejected.
        changed = (byte[])packet.Clone();
        int indexBase = MimicBeamWire.HeaderSize + 4 * MimicBeamWire.VertexSize;
        changed[indexBase] = 9;
        Check(!MimicBeamWire.Valid(changed, revision), "index out of range rejected");
        for (int at = 20; at <= 44; at += 4)
            foreach (float badValue in new float[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 1e10f, -1e10f })
            {
                changed = (byte[])packet.Clone(); FloatAt(changed, at, badValue);
                Check(!MimicBeamWire.Valid(changed, revision), "unsafe float " + at + " " + badValue);
            }
        changed = (byte[])packet.Clone(); FloatAt(changed, 32, -1f);
        Check(!MimicBeamWire.Valid(changed, revision), "negative radius rejected");
        changed = (byte[])packet.Clone(); FloatAt(changed, 32, 20000f);
        Check(!MimicBeamWire.Valid(changed, revision), "excessive radius rejected");
        changed = (byte[])packet.Clone(); FloatAt(changed, 20, 4096.1f);
        Check(!MimicBeamWire.Valid(changed, revision), "excessive world origin rejected");
        changed = (byte[])packet.Clone(); changed[48] = 40;
        Check(!MimicBeamWire.Valid(changed, revision), "layer out of range rejected");
        // Reassemble a full multipart frame from its fragments. The leader is a
        // header-only frame (Bytes 0..103), so we must allocate its geometry arrays
        // before any slice can be copied into it.
        byte[] leaderPacket = MimicBeamWire.Encode(big, revision, 0);
        MimicBeamWire.Frame leader = MimicBeamWire.HeaderOnly(leaderPacket);
        leader.Vertices = new MimicBeamVertex[big.Vertices.Length];
        leader.Indices = new ushort[big.Indices.Length];
        for (int chunk = 0; chunk < chunks; chunk++)
        {
            int sv, vc, si, ic;
            Check(MimicBeamWire.ReadInto(MimicBeamWire.Encode(big, revision, chunk), revision, leader,
                out sv, out vc, out si, out ic), "fragment slice " + chunk);
        }
        Check(MimicBeamWire.ValidFrame(leader), "reassembled frame valid");
        int startV, countV, startI, countI;
        changed = MimicBeamWire.Encode(big, revision, 1);
        FloatAt(changed, 20, 100);
        Check(!MimicBeamWire.ReadInto(changed, revision, leader, out startV, out countV, out startI, out countI),
            "mixed multipart pose rejected");
        changed = MimicBeamWire.Encode(big, revision, 1);
        changed[80] = 0;
        Check(!MimicBeamWire.ValidFragment(changed, revision), "chunk index must match slice offset");
        var bounds = Frame(0, 99, true, 1);
        bounds.Vertices[0].X = 512;
        Check(MimicBeamWire.Encode(bounds, revision, 0) == null, "quantized position overflow rejected");
        bounds.Vertices[0].X = -512;
        bounds.Vertices[0].NX = -.5f; bounds.Vertices[0].NY = 1f; bounds.Vertices[0].NZ = -1f;
        Check(MimicBeamWire.TryRead(MimicBeamWire.Encode(bounds, revision, 0), revision, out read)
            && read.Vertices[0].X == -512 && Math.Abs(read.Vertices[0].NX + .5f) < .0001f
            && read.Vertices[0].NY == 1 && read.Vertices[0].NZ == -1, "signed normals and position endpoint roundtrip");
        bounds.Vertices[0].NZ = float.NaN;
        Check(MimicBeamWire.Encode(bounds, revision, 0) == null, "invalid normal rejected");
        bounds.Vertices[0].NZ = 0;
        bounds.SortingOrder = float.NaN;
        Check(MimicBeamWire.Encode(bounds, revision, 0) == null, "invalid sorting rejected");
        changed = (byte[])packet.Clone(); changed[81] = 1;
        Check(!MimicBeamWire.ValidFragment(changed, revision), "reserved header rejected");
        changed = (byte[])packet.Clone(); changed[60] = 0; changed[61] = 65;
        Check(!MimicBeamWire.ValidFragment(changed, revision), "noncanonical sorting name rejected");
        Check(Math.Abs(leader.Vertices[3].X - big.Vertices[3].X) < 0.02f
            && Math.Abs(leader.Indices[120] - big.Indices[120]) == 0, "reassembled tail retained");

        MimicBeamWire.Replay replay = new MimicBeamWire.Replay();
        Check(replay.Accept(input, 0f, false), "first sample admitted");
        Check(!replay.Accept(input, 0.3f, false), "duplicate sample rejected");
        Check(replay.Count == 1, "duplicate does not allocate");
        Check(Draw(input, 0f, 0f) && Draw(input, 0f, MimicBeamWire.StaleAfter), "visible lease including boundary");
        Check(!Draw(input, 0f, MimicBeamWire.StaleAfter + 0.001f), "lost cease expires beam");
        Check(!Draw(Frame(0, 2, false, 1), 0f, 0f), "cease frame never draws");
        Check(!MimicBeamWire.CanDraw(input, 0f, 0f, false, false, true), "missing actor never draws");
        Check(!MimicBeamWire.CanDraw(input, 0f, 0f, true, true, true), "tombstoned actor never draws");
        Check(!MimicBeamWire.CanDraw(input, 0f, 0f, true, false, false), "hidden actor never draws");
        Check(!Draw(input, 1f, 0f) && !Draw(input, 0f, float.NaN) && !Draw(input, 0f, float.PositiveInfinity), "invalid render clock rejected");
        Check(!replay.Accept(Frame(1, 1, true, 1), 0f, true) && replay.Count == 1, "tombstone packet not stored");
        Check(!replay.Accept(Frame(1, 1, true, 1), float.NaN, false), "invalid receive clock rejected");
        Check(replay.Accept(Frame(0, 2, false, 1), 0.1f, false), "cease admitted immediately");
        Check(!replay.Accept(Frame(0, 1, true, 1), 0.11f, false), "late begin cannot revive ceased beam");
        Check(!replay.Accept(Frame(0, 2, true, 1), 5f, false), "duplicate cannot refresh a ceased lease");
        bool sameLease = replay.Count == 1;
        foreach (var pair in replay.Entries)
            sameLease &= pair.Value.ReceivedAt == 0.1f && !Draw(pair.Value.Frame, pair.Value.ReceivedAt, 0.2f);
        Check(sameLease, "duplicate does not extend lease");
        Check(replay.Accept(Frame(0, 3, true, 1), 5f, false), "new attack admitted after cease");
        Check(replay.Accept(Frame(1, uint.MaxValue, true, 1), 5f, false), "independent entity watermark");
        Check(replay.Accept(Frame(1, 1, false, 1), 5.1f, false), "sequence wrap advances");
        Check(!replay.Accept(Frame(1, uint.MaxValue, true, 1), 5.2f, false), "prewrap packet rejected after wrap");
        replay.Clear();
        Check(replay.Count == 0 && replay.Accept(Frame(0, 1, true, 1), 6f, false), "floor reset clears watermarks");
        replay.Clear();
        bool bounded = true;
        for (ushort id = 0; id < MimicBeamWire.MaxTracked; id++)
            bounded &= replay.Accept(Frame(id, 1, true, 1), 0f, false);
        Check(bounded && replay.Count == MimicBeamWire.MaxTracked, "bounded ledger fills");
        Check(!replay.Accept(Frame(MimicBeamWire.MaxTracked, 1, true, 1), 0f, false), "ledger overflow rejected");
        Check(replay.Accept(Frame(0, 2, false, 1), 0.1f, false), "existing cease accepted at capacity");
        replay.Remove(0);
        Check(replay.Count == MimicBeamWire.MaxTracked - 1
            && replay.Accept(Frame(MimicBeamWire.MaxTracked, 1, true, 1), 0.2f, false), "terminal releases ledger slot");
        Console.WriteLine("Mimic beam wire: " + checks + " checks, " + failures + " failures.");
        return failures == 0 ? 0 : 1;
    }
}
