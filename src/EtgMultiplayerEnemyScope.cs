namespace EtgMultiplayer
{
    // Alive-set convergence (plan V-6 / user ruling #7, 2026-09-20): the authority's
    // enemy snapshot set is (enemies in an awake room) ∪ (enemies inside some player's
    // gameplay viewport), never "every tracked enemy on this floor".
    //
    // This file is deliberately Unity-free.  tests/test_aliveset_contracts.ps1 compiles
    // exactly this file with csc and runs the decision table offline, the same way
    // test_r4_contracts.ps1 compiles the goop contract; the Unity-facing glue that
    // gathers these inputs lives in EtgMultiplayerEnemyViews.cs (PublishedEnemyScope).

    // A world-space rectangle.  The product converts its Rect into this shape so the
    // geometry below can be exercised without the engine.
    internal struct ScopeRect
    {
        public float xMin, yMin, xMax, yMax;

        public ScopeRect(float xMin, float yMin, float xMax, float yMax)
        {
            this.xMin = xMin;
            this.yMin = yMin;
            this.xMax = xMax;
            this.yMax = yMax;
        }

        public bool Contains(float x, float y, float pad)
        {
            return x >= xMin - pad && x <= xMax + pad && y >= yMin - pad && y <= yMax + pad;
        }
    }

    internal static class EnemyScopeConvergence
    {
        // The tolerance the remote-teleport path already applies to a reported camera
        // rectangle (TryRemoteViewport's ±2f).  Both readers of a viewport must agree
        // on what "inside" means, so the constant lives here and is used by both.
        public const float ViewportPad = 2f;

        // True when the point lies in any of the first `count` rectangles.  A null or
        // empty list answers false: "no player viewport is known", which is exactly the
        // state the room term then has to carry.
        public static bool AnyViewportContains(ScopeRect[] viewports, int count, float x, float y)
        {
            if (viewports == null) return false;
            if (count > viewports.Length) count = viewports.Length;
            for (int i = 0; i < count; i++)
                if (viewports[i].Contains(x, y, ViewportPad)) return true;
            return false;
        }

        // The decision table, one term per input.  Fail-open is a construction rule, not
        // a fallback branch: every input that could not be established has its own flag
        // and answers "send".  This trim is a bandwidth optimisation and must never be
        // the reason a player cannot see an enemy.
        //
        //   loading          floor load or dungeon generation is in progress
        //   rosterObserved   the authority's awake-room roster has been built at least once
        //   pointResolved    the enemy's world position could be read
        //   inViewport       the point is inside some player's gameplay rectangle
        //   roomResolved     the point maps to a room of the current dungeon
        //   roomAwake        that room is in the authority's awake roster
        //   roomVisible      the game's own camera currently shows that room
        //
        // The caller keeps the two terms this table does not own: `!sessionStarted`
        // (before a session, every tracked enemy is published) and the cross-floor gate
        // (an enemy is only published while its floor equals the authority's floor).
        public static bool ShouldSend(bool loading, bool rosterObserved, bool pointResolved,
            bool inViewport, bool roomResolved, bool roomAwake, bool roomVisible)
        {
            if (loading) return true;
            if (!rosterObserved) return true;
            if (!pointResolved) return true;
            if (inViewport) return true;
            if (!roomResolved) return true;
            return roomAwake || roomVisible;
        }
    }
}
