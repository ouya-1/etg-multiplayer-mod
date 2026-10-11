using System;
using System.IO;
using System.Text;
using EtgMultiplayer;

// Offline cases for the enemy alive-set convergence (plan V-6 / user ruling #7).
// Compiled by tests/test_aliveset_contracts.ps1 together with the shipped
// src/EtgMultiplayerEnemyScope.cs, so the decision table that the authority's snapshot
// trim follows is pinned without Unity and without the game.
//
// The composition helper below mirrors the two terms the caller owns in
// EtgMultiplayerMod.BroadcastEnemySnap (`!sessionStarted` publishes everything, a
// non-authority floor is never published) around EnemyScopeConvergence.ShouldSend.  If
// that composition changes, this file must change with it.
public static class AliveSetContractCases
{
    private static int checks;
    private static int failures;
    private static StreamWriter log;

    public static int Run(string outputDirectory)
    {
        checks = 0;
        failures = 0;
        using (log = new StreamWriter(Path.Combine(outputDirectory, "aliveset-cases.log"), false,
            new UTF8Encoding(false)))
        {
            log.AutoFlush = true;
            Write("alive-set convergence contract cases");

            CallerBoundaries();
            SnapshotSet();
            FailOpenDirections();
            ViewportGeometry();
            OldSemanticsCounterexample();

            Write("RESULT: " + (checks - failures) + "/" + checks + " passed; failures=" + failures);
        }
        return failures;
    }

    // The authority publishes an enemy when: sessionStarted is false (every tracked enemy,
    // any floor), else only on its own floor and only inside the converged set.
    private static bool Publish(bool sessionStarted, int enemyFloor, int authorityFloor, bool loading,
        bool rosterObserved, bool pointResolved, bool inViewport, bool roomResolved, bool roomAwake,
        bool roomVisible)
    {
        if (!sessionStarted) return true;
        if (enemyFloor != authorityFloor) return false;
        return EnemyScopeConvergence.ShouldSend(loading, rosterObserved, pointResolved, inViewport,
            roomResolved, roomAwake, roomVisible);
    }

    private static void CallerBoundaries()
    {
        // !sessionStarted: the whole tracked set is published, including another floor.
        Check(Publish(false, 7, 1, true, false, false, false, false, false, false),
            "before a session every tracked enemy is published, on any floor and even while loading");
        // Cross-floor: never published, even when it is inside an awake room and a viewport.
        Check(!Publish(true, 7, 1, false, true, true, true, true, true, true),
            "an enemy on another floor is never published, even inside an awake room and a viewport");
    }

    private static void SnapshotSet()
    {
        Check(Publish(true, 1, 1, false, true, true, false, true, true, false),
            "an enemy in an awake room is published");
        Check(Publish(true, 1, 1, false, true, true, false, true, false, true),
            "an enemy in a room the game's own camera shows is published");
        Check(Publish(true, 1, 1, false, true, true, true, true, false, false),
            "an enemy inside a player viewport is published even outside every awake room");
        Check(!Publish(true, 1, 1, false, true, true, false, true, false, false),
            "an enemy outside awake rooms and every viewport is filtered");
        Check(!Publish(true, 1, 1, false, true, true, false, true, false, false),
            "an observed-but-empty roster is authoritative: the trim still filters");
    }

    private static void FailOpenDirections()
    {
        // Each unresolved input answers "send" on its own, with every other term false.
        Check(Publish(true, 1, 1, true, false, false, false, false, false, false),
            "a floor load never filters");
        Check(Publish(true, 1, 1, false, false, false, false, false, false, false),
            "a roster that was never observed never filters");
        Check(Publish(true, 1, 1, false, true, false, false, false, false, false),
            "an unreadable enemy position never filters");
        Check(Publish(true, 1, 1, false, true, true, false, false, false, false),
            "a position that maps to no current-dungeon room never filters");
    }

    private static void ViewportGeometry()
    {
        ScopeRect[] one = new ScopeRect[] { new ScopeRect(0f, 0f, 10f, 10f) };
        ScopeRect[] many = new ScopeRect[] {
            new ScopeRect(0f, 0f, 10f, 10f), new ScopeRect(100f, 100f, 110f, 110f) };

        Check(EnemyScopeConvergence.AnyViewportContains(one, 1, 5f, 5f),
            "a point inside a viewport is inside");
        Check(!EnemyScopeConvergence.AnyViewportContains(one, 1, 5f, 20f),
            "a point beyond the pad is outside");
        Check(EnemyScopeConvergence.AnyViewportContains(one, 1, 12f, 5f),
            "the +-2f pad the remote-teleport path uses is applied here too");
        Check(!EnemyScopeConvergence.AnyViewportContains(one, 1, 12.5f, 5f),
            "the pad is a tolerance, not an unlimited reach");
        Check(EnemyScopeConvergence.AnyViewportContains(one, 1, -2f, -2f),
            "a point exactly on the padded corner is inside");
        Check(!EnemyScopeConvergence.AnyViewportContains(null, 0, 5f, 5f)
            && !EnemyScopeConvergence.AnyViewportContains(one, 0, 5f, 5f),
            "no known viewport contains nothing, so the room term has to carry the enemy");
        Check(EnemyScopeConvergence.AnyViewportContains(many, 2, 105f, 105f),
            "the point is tested against every known viewport, not only the first");
        Check(!EnemyScopeConvergence.AnyViewportContains(many, 2, 55f, 55f),
            "a point between two viewports is outside both");

        // The single-rectangle form is what the client's replica parking reads (its own
        // screen), so it is pinned in the inverted direction too: park when NOT contained.
        ScopeRect screen = new ScopeRect(-16f, -9f, 16f, 9f);
        Check(!screen.Contains(40f, 0f, EnemyScopeConvergence.ViewportPad),
            "a stale replica beyond the local screen is outside it and therefore parked");
        Check(screen.Contains(17f, 0f, EnemyScopeConvergence.ViewportPad),
            "a stale replica within the pad of the local screen keeps the ordinary reclaim");
        Check(!screen.Contains(19f, 0f, EnemyScopeConvergence.ViewportPad),
            "the pad does not extend the local screen indefinitely");
    }

    private static void OldSemanticsCounterexample()
    {
        // The defect this change closes: the old set was floor-only, so this enemy - on the
        // authority's floor, in no awake room and in no viewport - went out at 10 Hz.
        const bool sessionStarted = true;
        const int enemyFloor = 1, authorityFloor = 1;
        const bool loading = false, rosterObserved = true, pointResolved = true;
        const bool inViewport = false, roomResolved = true, roomAwake = false, roomVisible = false;

        bool oldSemantics = !sessionStarted || enemyFloor == authorityFloor;
        bool newSemantics = Publish(sessionStarted, enemyFloor, authorityFloor, loading, rosterObserved,
            pointResolved, inViewport, roomResolved, roomAwake, roomVisible);
        Check(oldSemantics, "the frozen floor-only rule sends a far-away enemy (counterexample holds)");
        Check(!newSemantics, "the converged rule does not send the same enemy");
        Check(oldSemantics && !newSemantics,
            "the two rules disagree exactly on the converged-away enemy");
    }

    private static void Check(bool passed, string message)
    {
        checks++;
        if (!passed) failures++;
        Write((passed ? "PASS " : "FAIL ") + message);
    }

    private static void Write(string line)
    {
        if (log != null) log.WriteLine(line);
        Console.Out.WriteLine(line);
    }
}
