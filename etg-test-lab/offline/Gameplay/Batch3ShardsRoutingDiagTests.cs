using System;
using EtgMultiplayer;

public static class Batch3ShardsRoutingDiagTests
{
    private static int checks;

    private static void Check(bool condition, string label)
    {
        checks++;
        if (!condition) throw new Exception("FAIL: " + label);
    }

    private static MimicBeamWire.Frame MakeValidBeamFrame()
    {
        MimicBeamWire.Frame f = new MimicBeamWire.Frame();
        f.Sequence = 1;
        f.EnemyId = 7;
        f.EmitterSlot = 0;
        f.Flags = MimicBeamWire.Visible | MimicBeamWire.Damaging;
        f.Collection = 12345u;
        f.X = 10f; f.Y = 20f; f.Z = 0f;
        f.Radius = 2f;
        f.ScaleX = 1f; f.ScaleY = 1f; f.ScaleZ = 1f;
        f.Layer = 0;
        f.SortingLayerName = "Default";
        f.SortingOrder = 0;
        f.ColorR = 255; f.ColorG = 255; f.ColorB = 255; f.ColorA = 255;
        f.Vertices = new MimicBeamVertex[4];
        for (int i = 0; i < 4; i++)
        {
            f.Vertices[i] = new MimicBeamVertex
            {
                X = i * 0.5f, Y = 0.25f, Z = 0f,
                NX = 0f, NY = 0f, NZ = -1f,
                U = 0.25f * i, V = 0.5f,
                R = 255, G = 255, B = 255, A = 255
            };
        }
        f.Indices = new ushort[] { 0, 1, 2, 2, 1, 3 };
        return f;
    }

    public static int Main()
    {
        try
        {
            // --- #15: Multi-component SpawnShardsOnDeath deterministic flattening ---
            // Simulates AdvancedDraGun: Neck/head comp0 (2 clusters), Neck/head comp1 (2 clusters),
            // left hand comp2 (1 cluster), right hand comp3 (1 cluster).
            int[] counts = new int[] { 2, 2, 1, 1 };
            Check(EtgMultiplayerPlugin.FlattenShardClusterOffset(counts, 0) == 0, "#15 comp0 offset=0");
            Check(EtgMultiplayerPlugin.FlattenShardClusterOffset(counts, 1) == 2, "#15 comp1 offset=2 (no collision with comp0)");
            Check(EtgMultiplayerPlugin.FlattenShardClusterOffset(counts, 2) == 4, "#15 comp2 offset=4");
            Check(EtgMultiplayerPlugin.FlattenShardClusterOffset(counts, 3) == 5, "#15 comp3 offset=5");
            Check(EtgMultiplayerPlugin.FlattenShardClusterOffset(counts, -1) == -1, "#15 negative index rejected");
            Check(EtgMultiplayerPlugin.FlattenShardClusterOffset(counts, 4) == -1, "#15 out-of-range index rejected");

            // Round-trip every (comp, localCluster) -> flatCluster -> (comp, localCluster)
            for (int comp = 0; comp < counts.Length; comp++)
            {
                int off = EtgMultiplayerPlugin.FlattenShardClusterOffset(counts, comp);
                for (int lc = 0; lc < counts[comp]; lc++)
                {
                    int flat = off + lc;
                    int resolvedComp, resolvedLocal;
                    bool ok = EtgMultiplayerPlugin.ResolveFlattenedShardClusterIndex(counts, flat,
                        out resolvedComp, out resolvedLocal);
                    Check(ok && resolvedComp == comp && resolvedLocal == lc,
                        "#15 round-trip flat=" + flat + " -> (" + comp + "," + lc + ")");
                }
            }
            int badComp, badLocal;
            Check(!EtgMultiplayerPlugin.ResolveFlattenedShardClusterIndex(counts, 6, out badComp, out badLocal),
                "#15 flat index past end fails cleanly");
            Check(!EtgMultiplayerPlugin.ResolveFlattenedShardClusterIndex(counts, -1, out badComp, out badLocal),
                "#15 negative flat index fails cleanly");
            // Single-component enemy preserves 0-based compatibility
            int[] single = new int[] { 3 };
            Check(EtgMultiplayerPlugin.FlattenShardClusterOffset(single, 0) == 0, "#15 single-comp offset=0");
            Check(EtgMultiplayerPlugin.ResolveFlattenedShardClusterIndex(single, 2, out badComp, out badLocal)
                && badComp == 0 && badLocal == 2, "#15 single-comp index 2 unchanged");
            // Zero-cluster sibling skipped cleanly
            int[] withEmpty = new int[] { 0, 2, 0, 1 };
            Check(EtgMultiplayerPlugin.FlattenShardClusterOffset(withEmpty, 3) == 2, "#15 zero-cluster sibling skipped");
            Check(EtgMultiplayerPlugin.ResolveFlattenedShardClusterIndex(withEmpty, 2, out badComp, out badLocal)
                && badComp == 3 && badLocal == 0, "#15 flat=2 resolves to comp3 local0");

            // --- #14: BossBarCountFrames 3-controller OR + strict want/lit subset ---
            Check(!EtgMultiplayerPlugin.IsAnyBossBarActive(false, false, false), "#14 all inactive -> false");
            Check(EtgMultiplayerPlugin.IsAnyBossBarActive(true, false, false), "#14 primary active -> true");
            Check(EtgMultiplayerPlugin.IsAnyBossBarActive(false, true, false), "#14 secondary active -> true");
            Check(EtgMultiplayerPlugin.IsAnyBossBarActive(false, false, true), "#14 side active -> true");
            Check(EtgMultiplayerPlugin.IsAnyBossBarActive(false, true, true), "#14 secondary+side -> true");

            long want = 0, lit = 0;
            // visible=0 even when active must NOT inflate lit > want
            EtgMultiplayerPlugin.AccumulateBossBarFrames(0, true, ref want, ref lit);
            Check(want == 0 && lit == 0, "#14 visible=0 does not increment want or lit");
            // visible=1 and secondary bar active
            EtgMultiplayerPlugin.AccumulateBossBarFrames(1, EtgMultiplayerPlugin.IsAnyBossBarActive(false, true, false),
                ref want, ref lit);
            Check(want == 1 && lit == 1, "#14 visible=1 secondary active increments both");
            // visible=1 and none active
            EtgMultiplayerPlugin.AccumulateBossBarFrames(1, false, ref want, ref lit);
            Check(want == 2 && lit == 1, "#14 visible=1 inactive increments only want");
            // visible=2 and side bar active
            EtgMultiplayerPlugin.AccumulateBossBarFrames(2, EtgMultiplayerPlugin.IsAnyBossBarActive(false, false, true),
                ref want, ref lit);
            Check(want == 3 && lit == 2 && lit <= want, "#14 visible=2 side active increments both and lit<=want");

            // --- #16: Precise MajorBreakable exclusion (no blanket enemy-child filter) ---
            Check(!EtgMultiplayerPlugin.ShouldExcludeMajorEnvironmentSync(false, false, false),
                "#16 ordinary MajorBreakable (including unconverted/mimic pedestal or breakable prop) stays synced");
            Check(EtgMultiplayerPlugin.ShouldExcludeMajorEnvironmentSync(true, false, false),
                "#16 NPC personal reward excluded");
            Check(EtgMultiplayerPlugin.ShouldExcludeMajorEnvironmentSync(false, true, false),
                "#16 replica or converted boss pedestal excluded");
            Check(EtgMultiplayerPlugin.ShouldExcludeMajorEnvironmentSync(false, false, true),
                "#16 BashelliskBodyController segment excluded");

            // --- #02: MimicBeam BuildFrame rejection classifier (diagnostic-only, thresholds untouched) ---
            bool hasUv, hasNormal, hasPos;
            float minU, maxU, minV, maxV, maxNormalAbs, maxPosAbs;

            MimicBeamWire.Frame valid = MakeValidBeamFrame();
            Check(MimicBeamWire.ValidGeometry(valid), "#02 valid frame passes ValidGeometry");
            byte rValid = EtgMultiplayerPlugin.ClassifyMimicBeamGeometryRejection(valid,
                out hasUv, out minU, out maxU, out minV, out maxV,
                out hasNormal, out maxNormalAbs, out hasPos, out maxPosAbs);
            Check(rValid == EtgMultiplayerPlugin.MimicBeamRejReasonNone, "#02 valid frame -> reason None");

            // UV out of [0,1] (e.g. tiling UV > 1 or negative UV) -> still rejected by ValidGeometry, classified as UV with extrema!
            MimicBeamWire.Frame uvBad = MakeValidBeamFrame();
            uvBad.Vertices[1].U = 2.5f;
            uvBad.Vertices[2].V = -0.25f;
            Check(!MimicBeamWire.ValidGeometry(uvBad), "#02 UV out-of-range STILL rejected (no blind relaxation)");
            byte rUv = EtgMultiplayerPlugin.ClassifyMimicBeamGeometryRejection(uvBad,
                out hasUv, out minU, out maxU, out minV, out maxV,
                out hasNormal, out maxNormalAbs, out hasPos, out maxPosAbs);
            Check(rUv == EtgMultiplayerPlugin.MimicBeamRejReasonUv && hasUv
                && maxU >= 2.49f && minV <= -0.24f, "#02 UV rejection classified with exact extrema");

            // Normal out of [-1,1] -> still rejected, classified as Normal with extrema
            MimicBeamWire.Frame nrmBad = MakeValidBeamFrame();
            nrmBad.Vertices[0].NX = 1.75f;
            Check(!MimicBeamWire.ValidGeometry(nrmBad), "#02 normal out-of-range STILL rejected");
            byte rNrm = EtgMultiplayerPlugin.ClassifyMimicBeamGeometryRejection(nrmBad,
                out hasUv, out minU, out maxU, out minV, out maxV,
                out hasNormal, out maxNormalAbs, out hasPos, out maxPosAbs);
            Check(rNrm == EtgMultiplayerPlugin.MimicBeamRejReasonNormal && hasNormal
                && maxNormalAbs >= 1.74f, "#02 normal rejection classified with exact extrema");

            // Position out of [-512, 511.98] -> classified as Pos
            MimicBeamWire.Frame posBad = MakeValidBeamFrame();
            posBad.Vertices[3].X = 600f;
            Check(!MimicBeamWire.ValidGeometry(posBad), "#02 pos out-of-range STILL rejected");
            byte rPos = EtgMultiplayerPlugin.ClassifyMimicBeamGeometryRejection(posBad,
                out hasUv, out minU, out maxU, out minV, out maxV,
                out hasNormal, out maxNormalAbs, out hasPos, out maxPosAbs);
            Check(rPos == EtgMultiplayerPlugin.MimicBeamRejReasonPos && hasPos
                && maxPosAbs >= 599.9f, "#02 pos rejection classified with exact extrema");

            // Collection missing -> classified as Collection
            MimicBeamWire.Frame colBad = MakeValidBeamFrame();
            colBad.Collection = 0;
            byte rCol = EtgMultiplayerPlugin.ClassifyMimicBeamGeometryRejection(colBad,
                out hasUv, out minU, out maxU, out minV, out maxV,
                out hasNormal, out maxNormalAbs, out hasPos, out maxPosAbs);
            Check(rCol == EtgMultiplayerPlugin.MimicBeamRejReasonCollection, "#02 missing collection classified");

            // Bad vertex count (not multiple of 4) -> VertexCount
            MimicBeamWire.Frame vBad = MakeValidBeamFrame();
            vBad.Vertices = new MimicBeamVertex[3];
            byte rV = EtgMultiplayerPlugin.ClassifyMimicBeamGeometryRejection(vBad,
                out hasUv, out minU, out maxU, out minV, out maxV,
                out hasNormal, out maxNormalAbs, out hasPos, out maxPosAbs);
            Check(rV == EtgMultiplayerPlugin.MimicBeamRejReasonVertexCount, "#02 bad vertex count classified");

            // Bad triangle count -> TriangleCount
            MimicBeamWire.Frame tBad = MakeValidBeamFrame();
            tBad.Indices = new ushort[] { 0, 1, 2 };
            byte rT = EtgMultiplayerPlugin.ClassifyMimicBeamGeometryRejection(tBad,
                out hasUv, out minU, out maxU, out minV, out maxV,
                out hasNormal, out maxNormalAbs, out hasPos, out maxPosAbs);
            Check(rT == EtgMultiplayerPlugin.MimicBeamRejReasonTriangleCount, "#02 bad triangle count classified");

            // Index out of range -> IndexRange
            MimicBeamWire.Frame iBad = MakeValidBeamFrame();
            iBad.Indices = new ushort[] { 0, 1, 2, 2, 1, 9 };
            byte rI = EtgMultiplayerPlugin.ClassifyMimicBeamGeometryRejection(iBad,
                out hasUv, out minU, out maxU, out minV, out maxV,
                out hasNormal, out maxNormalAbs, out hasPos, out maxPosAbs);
            Check(rI == EtgMultiplayerPlugin.MimicBeamRejReasonIndexRange, "#02 index out of range classified");

            // Bad header (e.g. NaN world X) -> Header
            MimicBeamWire.Frame hBad = MakeValidBeamFrame();
            hBad.X = float.NaN;
            byte rH = EtgMultiplayerPlugin.ClassifyMimicBeamGeometryRejection(hBad,
                out hasUv, out minU, out maxU, out minV, out maxV,
                out hasNormal, out maxNormalAbs, out hasPos, out maxPosAbs);
            Check(rH == EtgMultiplayerPlugin.MimicBeamRejReasonHeader, "#02 bad header classified");

            // Non-visible cease frame with valid header passes ValidGeometry and returns None
            MimicBeamWire.Frame ceaseOk = MakeValidBeamFrame();
            ceaseOk.Flags = 0;
            ceaseOk.Collection = 0;
            ceaseOk.Vertices = null;
            ceaseOk.Indices = null;
            Check(MimicBeamWire.ValidGeometry(ceaseOk), "#02 valid cease frame passes ValidGeometry");
            byte rCeaseOk = EtgMultiplayerPlugin.ClassifyMimicBeamGeometryRejection(ceaseOk,
                out hasUv, out minU, out maxU, out minV, out maxV,
                out hasNormal, out maxNormalAbs, out hasPos, out maxPosAbs);
            Check(rCeaseOk == EtgMultiplayerPlugin.MimicBeamRejReasonNone, "#02 valid cease frame -> None");

            // Non-visible cease frame with bad header (NaN X, null vertices) -> Header (NOT VertexCount)
            MimicBeamWire.Frame ceaseBadHdr = MakeValidBeamFrame();
            ceaseBadHdr.Flags = 0;
            ceaseBadHdr.Collection = 0;
            ceaseBadHdr.Vertices = null;
            ceaseBadHdr.Indices = null;
            ceaseBadHdr.X = float.NaN;
            Check(!MimicBeamWire.ValidGeometry(ceaseBadHdr), "#02 cease frame with bad header rejected");
            byte rCeaseBad = EtgMultiplayerPlugin.ClassifyMimicBeamGeometryRejection(ceaseBadHdr,
                out hasUv, out minU, out maxU, out minV, out maxV,
                out hasNormal, out maxNormalAbs, out hasPos, out maxPosAbs);
            Check(rCeaseBad == EtgMultiplayerPlugin.MimicBeamRejReasonHeader, "#02 cease frame bad header -> Header (not VertexCount)");

            // Strict threshold guard: UV > 1.0 or normal < -1.0 still rejected
            MimicBeamWire.Frame uvEps = MakeValidBeamFrame();
            uvEps.Vertices[0].U = 1.001f;
            Check(!MimicBeamWire.ValidGeometry(uvEps), "#02 UV=1.001 still rejected (threshold untouched)");
            MimicBeamWire.Frame nrmEps = MakeValidBeamFrame();
            nrmEps.Vertices[0].NY = -1.001f;
            Check(!MimicBeamWire.ValidGeometry(nrmEps), "#02 NY=-1.001 still rejected (threshold untouched)");

            // --- #15: FlushShardBurstBatch failure clears queue and never double-counts drops ---
            EtgMultiplayerPlugin flushFail = new EtgMultiplayerPlugin();
            flushFail.TestSeedShardBatch(20);
            flushFail.TestBroadcastSucceedsCount = 1; // first 16 succeed, remaining 4 fail
            flushFail.TestFlushShardBurstBatch();
            Check(flushFail.TestShardSent == 16, "#15 flush partial failure records sent=16");
            Check(flushFail.TestShardDropped == 4, "#15 flush partial failure drops remaining=4");
            Check(flushFail.TestShardBatchCount == 0, "#15 flush failure clears stale batch queue");
            flushFail.TestFlushShardBurstBatch();
            Check(flushFail.TestShardDropped == 4, "#15 second flush does not double-count dropped");

            Console.WriteLine("BATCH3_SHARDS_ROUTING_DIAG PASS checks=" + checks);
            return 0;
        }
        catch (Exception e)
        {
            Console.WriteLine("FAIL " + e.Message + " checks=" + checks);
            return 1;
        }
    }
}
