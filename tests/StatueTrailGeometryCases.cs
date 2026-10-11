using System;
using System.IO;
using System.Text;
using EtgMultiplayer;

// Offline cases for the statue combat-trail geometry core (r87, WORLD-point revision).
// Compiled by tests/test_statue_trail_geometry.ps1 together with the shipped Unity-free
// src/EtgMultiplayerStatueTrailGeometry.cs, so the world-point policy and the per-node
// parameter bounds the client applies to every trail are pinned without Unity and
// without the game.
//
// The decisions pinned here are exactly the ones a wrong value would silently corrupt:
// the client applies NO root offset to the host's world points (the native -20 is
// already baked into them, so adding it would double the depth), the width-curve
// endpoints carry a fail-closed band, and the per-node parameter sanity gates whether a
// node is drawn at all.
public static class StatueTrailGeometryCases
{
    private static int checks;
    private static int failures;
    private static StreamWriter log;

    public static int Run(string outputDirectory)
    {
        checks = 0; failures = 0;
        using (log = new StreamWriter(Path.Combine(outputDirectory, "statue-trail-geometry-cases.log"), false,
            new UTF8Encoding(false)))
        {
            log.AutoFlush = true;
            Write("statue combat-trail geometry contract cases (world-point revision)");

            RootOffset();
            Widths();
            Points();
            Parameters();
            MaterialHint();

            Write("RESULT: " + (checks - failures) + "/" + checks + " passed; failures=" + failures);
        }
        return failures;
    }

    // The native LevelUpCR parents m_currentEyeVfx at localPosition (0,0,-20), but the
    // wire carries *world* points sampled from the live host TrailRenderer, so that -20
    // is ALREADY inside every shipped point.  The client must therefore add NO further
    // offset; adding one would double the depth and push the ribbon off the statue.
    private static void RootOffset()
    {
        Check(StatueTrailGeometry.RootOffsetZ == 0f, "world points get no extra root offset");
        StatueTrailGeometry.Point p = StatueTrailGeometry.WorldToReplica(1.75f, 2.9375f, -16.3125f);
        Check(Math.Abs(p.x - 1.75f) < 0.0001f, "world X preserved");
        Check(Math.Abs(p.y - 2.9375f) < 0.0001f, "world Y preserved");
        Check(Math.Abs(p.z + 16.3125f) < 0.0001f, "world Z preserved (no double -20)");
        StatueTrailGeometry.Point q = StatueTrailGeometry.WorldToReplica(0f, 0f, -20f);
        Check(Math.Abs(q.z + 20f) < 0.0001f, "an already-composed -20 world Z is untouched");
    }

    // The authored width curve is (0 -> 0.2, 1 -> 0.15).  A valid pair is passed
    // through; a degenerate/non-finite pair is refused; an over-wide pair is clamped.
    private static void Widths()
    {
        float start, end;
        Check(StatueTrailGeometry.Widths(0.2f, 0.15f, out start, out end)
            && Math.Abs(start - 0.2f) < 0.0001f && Math.Abs(end - 0.15f) < 0.0001f, "authored width pair preserved");
        Check(StatueTrailGeometry.Widths(0f, 0f, out start, out end) == false, "zero-width pair refused");
        Check(StatueTrailGeometry.Widths(float.NaN, 0.15f, out start, out end) == false, "NaN width refused");
        Check(StatueTrailGeometry.Widths(float.PositiveInfinity, 0.15f, out start, out end) == false, "infinite width refused");
        Check(StatueTrailGeometry.Widths(-1f, 0.15f, out start, out end)
            && start == 0f && Math.Abs(end - 0.15f) < 0.0001f, "negative width clamped to zero, not drawn negative");
        Check(StatueTrailGeometry.Widths(1000f, 0.15f, out start, out end)
            && Math.Abs(start - StatueTrailWire.MaxWidth) < 0.0001f, "over-wide start clamped to the wire ceiling");
        Check(StatueTrailGeometry.AuthoredStartWidth == 0.2f && StatueTrailGeometry.AuthoredEndWidth == 0.15f,
            "authored endpoints documented");
    }

    // A world point must be finite and inside the wire's world bound, so a garbage
    // sample can never be drawn or shipped.
    private static void Points()
    {
        Check(StatueTrailGeometry.PointOk(1.75f, 2.9375f, -16.3125f), "authored world point accepted");
        Check(!StatueTrailGeometry.PointOk(float.NaN, 0f, 0f), "NaN point refused");
        Check(!StatueTrailGeometry.PointOk(0f, float.PositiveInfinity, 0f), "infinite point refused");
        Check(!StatueTrailGeometry.PointOk(StatueTrailWire.MaxWorld + 1f, 0f, 0f), "over-bound point refused");
    }

    private static void Parameters()
    {
        Check(StatueTrailGeometry.CapsOk(0, 0), "authored caps accepted");
        Check(StatueTrailGeometry.CapsOk(StatueTrailWire.MaxCapVertices, StatueTrailWire.MaxCapVertices),
            "cap ceiling accepted");
        Check(!StatueTrailGeometry.CapsOk(StatueTrailWire.MaxCapVertices + 1, 0), "over-cap corners refused");
        Check(!StatueTrailGeometry.CapsOk(0, StatueTrailWire.MaxCapVertices + 1), "over-cap caps refused");
        Check(StatueTrailGeometry.AlignmentOk(0) && StatueTrailGeometry.AlignmentOk(1), "authored alignments accepted");
        Check(!StatueTrailGeometry.AlignmentOk(2), "out-of-range alignment refused");
        Check(StatueTrailGeometry.TextureModeOk(0) && StatueTrailGeometry.TextureModeOk(3),
            "authored texture modes accepted");
        Check(!StatueTrailGeometry.TextureModeOk(4), "out-of-range texture mode refused");
        Check(StatueTrailGeometry.AuthoredTime == 0.2f
            && StatueTrailGeometry.AuthoredMinVertexDistance == 0.1f, "authored time/spacing documented");
    }

    private static void MaterialHint()
    {
        Check(!StatueTrailGeometry.MaterialHint(null), "null is the no-hint sentinel");
        Check(!StatueTrailGeometry.MaterialHint(""), "empty string is the no-hint sentinel");
        Check(StatueTrailGeometry.MaterialHint("BossStatueEyeTrailMaterial"), "a real material name is honoured");
    }

    private static void Check(bool value, string label)
    {
        checks++;
        if (!value) { failures++; Write("FAIL " + label); }
        else Write("ok   " + label);
    }

    private static void Write(string line) { log.WriteLine(line); }
}
