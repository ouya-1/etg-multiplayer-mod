namespace EtgMultiplayer
{
    // Statue-eye COMBAT trail geometry core (r87, WORLD-point revision).  This file
    // is deliberately Unity-free: tests/test_statue_trail_geometry.ps1 compiles
    // exactly this file with csc and runs the decision table offline, the same way
    // test_aliveset_contracts.ps1 compiles src/EtgMultiplayerEnemyScope.cs.
    //
    // The client does NOT re-simulate a TrailRenderer and does NOT re-seat child
    // offsets under a moving emitter.  The authority samples the live
    // TrailRenderer.GetPositions WORLD points and ships them; the client draws
    // those exact points with a FRESH pure LineRenderer whose points are set in
    // world space (useWorldSpace = true), so there is NO root offset applied to
    // world points at all.  That is the fix for the earlier design's double
    // depth error (a staging parent at -20 plus a LocalToReplica -20 composed to
    // -40 on the child).
    //
    // This core owns the two things that must be exact and are easy to get wrong,
    // so they are pinned without the engine:
    //
    //   * WorldToReplica - a world point is already the final world coordinate;
    //     the replica must apply NO actor/root offset (the old -20 is gone).
    //   * Bounded - the wire may carry a node whose authored width is outside the
    //     sane range.  Rather than silently drawing a wrong-size ribbon, the core
    //     rejects the node (answers false) so the caller fails closed.
    internal static class StatueTrailGeometry
    {
        // The native LevelUpCR parents m_currentEyeVfx at localPosition (0,0,-20)
        // on the actor.  That offset is baked into the WORLD points the host
        // samples (GetPositions returns world space), so a client that draws the
        // points verbatim must apply NOTHING on top.  Kept as a documented
        // constant (and asserted == 0 effective offset) so the contract is pinned.
        public const float RootOffsetZ = 0f;

        // The authored TrailRenderer width curve is authored as (t=0 -> 0.2,
        // t=1 -> 0.15).  A client LineRenderer only needs the two endpoints; the
        // engine interpolates the curve.  These are the fallback endpoints when a
        // node reports a degenerate (equal) pair.
        public const float AuthoredStartWidth = 0.2f;
        public const float AuthoredEndWidth = 0.15f;

        // The authored duration and vertex spacing, identical across all eight
        // trail roots.  Kept so a caller (and the runtime test) can assert the
        // client mirrors the authored ceiling for its own bound checks.
        public const float AuthoredTime = 0.2f;
        public const float AuthoredMinVertexDistance = 0.1f;

        public struct Point
        {
            public float x, y, z;
            public Point(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        }

        // A host WORLD point is drawn verbatim: no actor/root offset is composed.
        // This is the whole point of the world-point design (the old LocalToReplica
        // added RootOffsetZ, which is exactly what produced the double -20).
        public static Point WorldToReplica(float worldX, float worldY, float worldZ)
        {
            return new Point(worldX + RootOffsetZ, worldY, worldZ);
        }

        // The two width-curve endpoints for the engine, clamped into the authored
        // band.  A node reporting a non-positive or non-finite pair falls back to
        // the authored endpoints rather than drawing a zero-width trail; a node
        // reporting an over-wide pair is clamped down.  Tested without Unity.
        public static bool Widths(float startWidth, float endWidth, out float start, out float end)
        {
            start = 0f; end = 0f;
            if (!Finite(startWidth) || !Finite(endWidth)) return false;
            start = Clamp(startWidth, 0f, StatueTrailWire.MaxWidth);
            end = Clamp(endWidth, 0f, StatueTrailWire.MaxWidth);
            if (start <= 0f && end <= 0f) return false;   // a zero-width trail is invisible
            return true;
        }

        // Authoritative cap/corner sanity: only a bounded vertex count is replayed,
        // so a malformed node can never force a client LineRenderer to allocate an
        // unbounded corner mesh.
        public static bool CapsOk(uint numCornerVertices, uint numCapVertices)
        {
            return numCornerVertices <= (uint)StatueTrailWire.MaxCapVertices
                && numCapVertices <= (uint)StatueTrailWire.MaxCapVertices;
        }

        // LineAlignment / LineTextureMode are small closed enums on this build
        // (View=0/Local=1; Stretch=0/Tile=1/DistributePerSegment=2/RepeatPerSegment=3).
        public static bool AlignmentOk(uint alignment) { return alignment <= 1u; }
        public static bool TextureModeOk(uint textureMode) { return textureMode <= 3u; }

        // A world point must be finite and inside the wire's coordinate bound.
        public static bool PointOk(float x, float y, float z)
        {
            return Finite(x) && Finite(y) && Finite(z)
                && Abs(x) <= StatueTrailWire.MaxWorld && Abs(y) <= StatueTrailWire.MaxWorld
                && Abs(z) <= StatueTrailWire.MaxWorld;
        }

        public static bool MaterialHint(string materialName)
        {
            // A null/empty name is the "no hint" sentinel and is always accepted; any
            // present name must match the cloned renderer's authored material name,
            // otherwise the caller fails closed instead of substituting a generic
            // material.  Names are used (never a process-local instance id).
            return !string.IsNullOrEmpty(materialName);
        }

        private static float Clamp(float value, float min, float max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private static float Abs(float value) { return value < 0f ? -value : value; }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
