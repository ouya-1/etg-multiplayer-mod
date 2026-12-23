using System;
using EtgMultiplayer;
internal static class StatueTrailWireTests
{
    private static int checks;
    private static void Check(bool value, string label)
    { if (!value) throw new Exception(label); checks++; Console.WriteLine("PASS " + label); }
    private static StatueTrailWire.TrailNode Node(uint id, float x, float y, float z)
    { return new StatueTrailWire.TrailNode { Id=id, WorldPoints=new [] { x, y, z },
        StartWidth=0.2f, EndWidth=0.15f, WidthMultiplier=1f, MaterialIndex=0, Enabled=true }; }
    private static byte[] Mutant(byte[] source, int index, byte value)
    { byte[] copy = (byte[])source.Clone(); copy[index] = value; return copy; }
    private static byte[] Truncate(byte[] source, int drop)
    { byte[] copy = new byte[source.Length - drop]; Array.Copy(source, copy, copy.Length); return copy; }
    public static int Main()
    {
        try
        {
            var roundtripNode = Node(1, 0.05f, -0.1f, -16.3125f); roundtripNode.MaterialIndex = 1;
            var frame = new StatueTrailWire.Frame { Level=2, Enemy=51, Sequence=1,
                Materials=new [] { "authored" },
                Trails=new [] { roundtripNode } };
            byte[][] data = StatueTrailWire.Encode(frame, 97);
            StatueTrailWire.Frame decoded = null;
            Check(data != null && data.Length==1 && data[0][4]==0xB6 && data[0][5]==StatueTrailWire.Variant && data[0][14]==2
                && StatueTrailWire.TryRead(data[0],97,out decoded) && decoded.Level==2
                && decoded.Trails.Length==1 && decoded.Trails[0].MaterialIndex==1
                && decoded.Materials!=null && decoded.Materials.Length==1 && decoded.Materials[0]=="authored"
                && decoded.Trails[0].Enabled, "trail opcode roundtrip variant1 level+material");
            Check(decoded != null && Math.Abs(decoded.Trails[0].WorldPoints[2] + 16.3125f) < 0.0001f, "authored world Z carried exactly");
            // Variant isolation: the intro decoder must reject a trail frame and the
            // trail decoder must reject an intro frame, even though both are 0xB6.
            BeholsterChargeWire.Frame introFrame;
            Check(!StatueEyeWire.TryRead(data[0], 97, out introFrame), "intro decoder rejects variant1 trail frame");
            Check(StatueEyeWire.Variant(data[0]) == StatueTrailWire.Variant, "statue eye wire reports variant1");
            Check(StatueEyeWire.Valid(data[0], 97), "shared opcode validator accepts trail frame");
            var intro = new BeholsterChargeWire.Frame { Enemy=51, Sequence=1,
                Sprites=new [] { new BeholsterChargeWire.Sprite {Id=1, Collection=123, Kind=1, Frame=48, X=11, Y=12} } };
            byte[] introPacket = StatueEyeWire.Encode(intro, 97);
            Check(introPacket[5]==0 && StatueEyeWire.Valid(introPacket,97), "variant0 intro stays byte-identical and valid");
            Check(!StatueTrailWire.Valid(introPacket,97), "trail decoder rejects variant0 intro frame");
            // Parser never mutates the received buffer.
            byte saved5 = data[0][5];
            StatueTrailWire.Valid(data[0],97);
            Check(data[0][5]==saved5, "trail parser never mutates received packet");
            // Revision is enforced.
            Check(!StatueTrailWire.Valid(data[0],96), "mixed revision rejected");
            // Bounds: out-of-range level, excessive trails, duplicate/zero id, NaN, over-wide.
            var bad = new StatueTrailWire.Frame { Level=4, Enemy=51, Sequence=2, Trails=new [] { Node(1,0,0,0) } };
            Check(StatueTrailWire.Encode(bad,97)==null, "out-of-range level rejected");
            bad.Level=1; bad.Trails=new [] { Node(1,0,0,0), Node(2,0,0,0), Node(3,0,0,0), Node(4,0,0,0), Node(5,0,0,0) };
            Check(StatueTrailWire.Encode(bad,97)==null, "excessive trails rejected not silently dropped");
            bad.Trails=new [] { Node(1,0,0,0), Node(1,0,0,0) };
            Check(StatueTrailWire.Encode(bad,97)==null, "duplicate id rejected");
            bad.Trails=new [] { Node(0,0,0,0) };
            Check(StatueTrailWire.Encode(bad,97)==null, "zero id rejected");
            bad.Trails=new [] { Node(1,0,0,0) }; bad.Trails[0].WorldPoints[0]=float.NaN;
            Check(StatueTrailWire.Encode(bad,97)==null, "NaN world point rejected");
            bad.Trails[0].WorldPoints=new [] { 0f, 0f, 0f }; bad.Trails[0].StartWidth=float.PositiveInfinity;
            Check(StatueTrailWire.Encode(bad,97)==null, "infinite width rejected");
            bad.Trails[0].StartWidth=0.2f; bad.Trails[0].EndWidth=0f; bad.Trails[0].StartWidth=0f;
            Check(StatueTrailWire.Encode(bad,97)==null, "zero-width node rejected");
            bad.Trails[0].StartWidth=0.2f; bad.Trails[0].EndWidth=0.15f; bad.Trails[0].Alignment=2;
            Check(StatueTrailWire.Encode(bad,97)==null, "bad alignment rejected");
            bad.Trails[0].Alignment=0; bad.Trails[0].TextureMode=4;
            Check(StatueTrailWire.Encode(bad,97)==null, "bad texture mode rejected");
            // Explicit end frame: zero trails is a legal, meaningful frame.
            var endFrame = new StatueTrailWire.Frame { Level=2, Enemy=51, Sequence=9, Visible=false };
            byte[][] endPackets = StatueTrailWire.Encode(endFrame, 97);
            Check(endPackets != null && endPackets.Length==1 && StatueTrailWire.TryRead(endPackets[0],97,out decoded)
                && decoded.Trails.Length==0 && !decoded.Visible, "explicit end frame accepted");
            // Multipart: a long world history splits into chunks that reassemble.
            StatueTrailWire.TrailNode[] bigNodes = new StatueTrailWire.TrailNode[StatueTrailWire.MaxTrails];
            for (int n=0;n<bigNodes.Length;n++)
            {
                float[] longPoints = new float[50*3];
                for (int p=0;p<50;p++){ longPoints[p*3]=p*0.1f; longPoints[p*3+1]=2f; longPoints[p*3+2]=-16f; }
                bigNodes[n] = new StatueTrailWire.TrailNode { Id=(uint)(n+1), WorldPoints=longPoints, StartWidth=0.2f,
                    EndWidth=0.15f, WidthMultiplier=1f, Enabled=true };
            }
            var big = new StatueTrailWire.Frame { Level=1, Enemy=51, Sequence=3, Visible=true, Trails=bigNodes };
            byte[][] chunks = StatueTrailWire.Encode(big,97);
            Check(chunks != null && chunks.Length>=2, "long snapshot splits into multiple bounded chunks");
            int nodeTotal = 0;
            for (int c=0;c<chunks.Length;c++)
            {
                StatueTrailWire.Frame part; byte idx, cnt; string[] mats;
                Check(chunks[c].Length<=WireProtocol.MaxInnerPayload, "chunk within datagram budget");
                Check(StatueTrailWire.TryReadChunk(chunks[c],97,out part,out idx,out cnt,out mats)
                    && cnt==chunks.Length && idx==c, "chunk header index/count consistent");
                nodeTotal += part.Trails.Length;
            }
            Check(nodeTotal==bigNodes.Length, "chunk nodes reassemble to the original node count");
            // Replay bookkeeping.
            var replay = new StatueTrailWire.Replay();
            var f1 = new StatueTrailWire.Frame { Level=1, Enemy=51, Sequence=1, Trails=new [] { Node(1,0,0,0) } };
            Check(replay.Accept(f1,1f,false), "first trail frame accepted");
            Check(!replay.Accept(f1,1.1f,false), "duplicate sequence rejected");
            var f2 = new StatueTrailWire.Frame { Level=1, Enemy=51, Sequence=2, Trails=new [] { Node(1,0,0,0) } };
            Check(replay.Accept(f2,1.2f,false), "advancing sequence accepted");
            var f1b = new StatueTrailWire.Frame { Level=1, Enemy=51, Sequence=1, Trails=new [] { Node(1,0,0,0) } };
            Check(!replay.Accept(f1b,1.3f,false), "older sequence rejected (monotonic)");
            Check(!replay.Accept(f2,1.3f,true), "tombstoned owner rejected");
            Check(!StatueTrailWire.Fresh(1f,2f), "stale reply expires");
            Check(StatueTrailWire.Fresh(1f,1.2f), "fresh reply accepted");
            // Header flags: only bit0 (visible) may be set; a reserved bit must reject.
            byte[] reserved = (byte[])data[0].Clone(); reserved[15] = 0x02;
            Check(!StatueTrailWire.Valid(reserved,97), "reserved flag bit rejected");
            // Material table: bounded, self-describing, and never silently truncated.
            Check(StatueTrailWire.MaxMaterials > 0 && StatueTrailWire.MaxMaterialBytes > 0,
                "material table capacity is bounded");
            var overflow = new StatueTrailWire.Frame { Level=1, Enemy=51, Sequence=3,
                Materials=new [] { "a","b","c","d","e" }, Trails=new [] { Node(1,0,0,0) } };
            Check(StatueTrailWire.Encode(overflow,97)==null, "excessive material table rejected not truncated");
            var indexBad = new StatueTrailWire.Frame { Level=1, Enemy=51, Sequence=3,
                Materials=new [] { "a" }, Trails=new [] { new StatueTrailWire.TrailNode {
                    Id=1, WorldPoints=new [] { 0f,0f,0f }, StartWidth=0.2f, EndWidth=0.15f,
                    WidthMultiplier=1f, MaterialIndex=2, Enabled=true } } };
            Check(StatueTrailWire.Encode(indexBad,97)==null, "material index beyond table rejected");
            var noHint = new StatueTrailWire.Frame { Level=1, Enemy=51, Sequence=3,
                Trails=new [] { new StatueTrailWire.TrailNode {
                    Id=1, WorldPoints=new [] { 0f,0f,0f }, StartWidth=0.2f, EndWidth=0.15f,
                    WidthMultiplier=1f, MaterialIndex=0, Enabled=true } } };
            byte[][] noHintPackets = StatueTrailWire.Encode(noHint,97);
            Check(noHintPackets != null && StatueTrailWire.TryRead(noHintPackets[0],97,out decoded)
                && decoded.Materials.Length==0 && decoded.Trails[0].MaterialIndex==0,
                "zero-material frame (no hint) roundtrips");
            // Mutants: every structural corruption of a valid trailer must be rejected,
            // never decoded as a partially-trusted frame.
            byte[] one = data[0];
            foreach (var mutant in new [] {
                Mutant(one, 4, 0xB7),            // wrong inner opcode
                Mutant(one, 5, 0x02),            // wrong variant
                Mutant(one, 18, 0x60),           // wrong revision
                Truncate(one, 1),                // short buffer
                Truncate(one, one.Length-1) })   // missing pad terminator
            { Check(!StatueTrailWire.Valid(mutant,97), "mutant rejected: "+mutant.Length); }
            // Additional structural mutants: bad point count, over-wide multiplier,
            // bad cap vertices, non-finite point, missing material hint name bound.
            bad.Trails[0].Alignment=0; bad.Trails[0].TextureMode=0;
            bad.Trails[0].WorldPoints=new float[(StatueTrailWire.MaxPoints+1)*3];
            Check(StatueTrailWire.Encode(bad,97)==null, "point count above MaxPoints rejected");
            bad.Trails[0].WorldPoints=new float[0];
            byte[][] emptyNode = StatueTrailWire.Encode(bad,97);
            Check(emptyNode != null && StatueTrailWire.TryRead(emptyNode[0],97,out decoded)
                && decoded.Trails.Length == 1 && decoded.Trails[0].PointCount == 0,
                "empty native history preserves authored node identity");
            bad.Trails[0].WorldPoints=null;
            Check(StatueTrailWire.Encode(bad,97)==null, "missing point list rejected");
            bad.Trails[0].WorldPoints=new [] { 0f,0f,0f };
            bad.Trails[0].WidthMultiplier=StatueTrailWire.MaxWidthMultiplier+1f;
            Check(StatueTrailWire.Encode(bad,97)==null, "over-wide multiplier rejected");
            bad.Trails[0].WidthMultiplier=1f; bad.Trails[0].NumCapVertices=StatueTrailWire.MaxCapVertices+1;
            Check(StatueTrailWire.Encode(bad,97)==null, "excessive cap vertices rejected");
            bad.Trails[0].NumCapVertices=0; bad.Trails[0].NumCornerVertices=StatueTrailWire.MaxCapVertices+1;
            Check(StatueTrailWire.Encode(bad,97)==null, "excessive corner vertices rejected");
            bad.Trails[0].NumCornerVertices=0; bad.Trails[0].WorldPoints=new [] { StatueTrailWire.MaxWorld+1f,0f,0f };
            Check(StatueTrailWire.Encode(bad,97)==null, "world point beyond MaxWorld rejected");
            var longName = new StatueTrailWire.Frame { Level=1, Enemy=51, Sequence=3,
                Materials=new [] { new string('x', StatueTrailWire.MaxMaterialBytes+1) }, Trails=new [] { Node(1,0,0,0) } };
            Check(StatueTrailWire.Encode(longName,97)==null, "over-long material name rejected");
            // Multipart header consistency: chunk header corruptions must reject.
            // (TryReadChunk validates the chunk's OWN header and node framing; the
            // index/count consistency vs the stream is enforced by the assembler, so
            // a corrupt count byte is checked here only for index/count sanity.)
            StatueTrailWire.Frame mPart; byte mIdx, mCnt; string[] mMats;
            byte[] chunkMutant2 = (byte[])chunks[0].Clone(); chunkMutant2[16] = 0xFF;
            Check(!StatueTrailWire.TryReadChunk(chunkMutant2,97,out mPart,out mIdx,out mCnt,out mMats),
                "chunk index beyond count rejected");
            byte[] chunkMutant3 = (byte[])chunks[0].Clone(); chunkMutant3[18] = 0x60;
            Check(!StatueTrailWire.TryReadChunk(chunkMutant3,97,out mPart,out mIdx,out mCnt,out mMats),
                "chunk wrong revision rejected");
            Console.WriteLine("STATUE-TRAIL-WIRE PASS checks="+checks+" (offline only)"); return 0;
        }
        catch(Exception e) { Console.WriteLine("FAIL "+e); return 1; }
    }
}
