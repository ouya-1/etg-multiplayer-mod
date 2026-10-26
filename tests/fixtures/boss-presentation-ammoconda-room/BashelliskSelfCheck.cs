using System;
using System.Globalization;
using System.Text;

public static class BashelliskSelfCheck
{
    private static RealPlayProbe.BashelliskHostSample Host(int segments, int pickups, bool mid, float hp, bool alive, string clip)
    {
        RealPlayProbe.BashelliskHostSample h = new RealPlayProbe.BashelliskHostSample();
        h.BossPresent = true; h.HeadPresent = true; h.HasSegments = true; h.Segments = segments;
        h.HasPickups = true; h.Pickups = pickups; h.MidPickup = mid;
        h.HasHealth = true; h.Hp = hp; h.HpMax = 100f; h.Alive = alive; h.Clip = clip;
        return h;
    }

    private static RealPlayProbe.BashelliskClientSample Client(bool present, int frames, int parts, bool alive, int streams, int closed, bool terminal)
    {
        RealPlayProbe.BashelliskClientSample c = new RealPlayProbe.BashelliskClientSample();
        c.ReplicaPresent = present; c.HasFrames = present; c.Frames = frames; c.Parts = parts; c.HeadController = present;
        c.HasDeathStreams = present; c.DeathStreams = streams; c.DeathClosed = closed; c.DeathViews = streams > 0 ? 1 : 0;
        c.DeathTerminal = terminal; c.ReplicaAlive = alive;
        return c;
    }

    // #347/#85: the real client sequence is "replica present" -> "replica destroyed by the death
    // view" while the death stream is still alive. HasDeathStreams is independent of presence.
    private static RealPlayProbe.BashelliskObservationState ScenarioDeathAfterReplicaGone()
    {
        RealPlayProbe.BashelliskObservationState st = new RealPlayProbe.BashelliskObservationState();
        st.Client(Client(true, 1, 11, true, 0, 0, false), 0f);
        RealPlayProbe.BashelliskClientSample dying = Client(false, 0, 0, false, 1, 0, true);
        dying.HasDeathStreams = true; dying.DeathViews = 1;
        // The death view destroys the replica; these are its own scene objects, the only
        // per-segment death presentation that survives that destruction.
        dying.HasDeathViewObjects = true; dying.DeathViewParts = 7; dying.DeathViewEffects = 2;
        st.Client(dying, 0.25f);
        RealPlayProbe.BashelliskClientSample closed = dying;
        closed.DeathClosed = 1;
        st.Client(closed, 0.5f);
        st.Client(NoClient(), 0.75f);
        st.CloseStages("loop-exit");
        return st;
    }

    // Same window as ScenarioDeathAfterReplicaGone but with no death-view objects at all: the
    // stream table alone must not produce a per-segment part/effect count.
    private static RealPlayProbe.BashelliskObservationState ScenarioDeathStreamWithoutViewObjects()
    {
        RealPlayProbe.BashelliskObservationState st = new RealPlayProbe.BashelliskObservationState();
        st.Client(Client(true, 1, 11, true, 0, 0, false), 0f);
        RealPlayProbe.BashelliskClientSample dying = Client(false, 0, 0, false, 1, 0, true);
        dying.HasDeathStreams = true; dying.DeathViews = 1;
        dying.HasDeathViewObjects = true; dying.DeathViewParts = 0; dying.DeathViewEffects = 0;
        st.Client(dying, 0.25f);
        st.CloseStages("loop-exit");
        return st;
    }

    private static RealPlayProbe.BashelliskClientSample NoClient()
    {
        return new RealPlayProbe.BashelliskClientSample();
    }

    private static void Absent(RealPlayProbe.BashelliskObservationState st, float now, int frame, bool roomCleared)
    {
        RealPlayProbe.BashelliskHostSample gone = new RealPlayProbe.BashelliskHostSample();
        gone.BossPresent = false;
        st.Host(gone, now, frame, roomCleared);
    }

    // Full observation: intro, fight, explicit health-zero death samples, client death streams, retire.
    private static RealPlayProbe.BashelliskObservationState ScenarioFull(bool omitSegments, bool omitPickups, bool omitStreams, bool omitHealth)
    {
        RealPlayProbe.BashelliskObservationState st = new RealPlayProbe.BashelliskObservationState();
        st.Product = "1a02f823(synthetic)"; st.Role = "A"; st.Room = "BashelliskRoom01@(1, 2)";
        st.Intro(true, 100, 400, 3, 2);
        if (!omitHealth) st.FixtureHealth(100f);
        for (int i = 0; i < 8; i++)
        {
            RealPlayProbe.BashelliskHostSample h = Host(3 + (i >= 4 ? 2 : 0), i >= 3 ? 1 : 0, i == 3 || i == 4, 100f - i * 10f, true, "intro");
            if (omitSegments) h.HasSegments = false;
            if (omitPickups) h.HasPickups = false;
            st.Host(h, i * 0.25f, 100 + i, false);
        }
        for (int i = 0; i < 6; i++)
        {
            RealPlayProbe.BashelliskHostSample h = Host(5 - i, 0, false, 0f, i == 0, "death");
            if (omitSegments) h.HasSegments = false;
            if (omitPickups) h.HasPickups = false;
            st.Host(h, 2f + i * 0.3f, 200 + i, false);
        }
        for (int i = 0; i < 8; i++)
        {
            RealPlayProbe.BashelliskClientSample c = Client(i < 6, 3, i < 3 ? 3 : 5, i < 4, i >= 4 ? 1 : 0, i >= 5 ? 1 : 0, i >= 5);
            if (omitStreams) c.HasDeathStreams = false;
            st.Client(c, 3f + i * 0.3f);
        }
        Absent(st, 6f, 300, true);
        st.Client(NoClient(), 6f);
        st.CloseStages("loop-exit");
        return st;
    }

    // Instant removal after a health drop, room NOT cleared: the hp branch alone must accept the edge.
    private static RealPlayProbe.BashelliskObservationState ScenarioHpOnly()
    {
        RealPlayProbe.BashelliskObservationState st = new RealPlayProbe.BashelliskObservationState();
        st.Product = "1a02f823(synthetic-hp-only)"; st.Role = "A"; st.Room = "BashelliskRoom01@(1, 2)";
        st.FixtureHealth(100f);
        for (int i = 0; i < 6; i++) st.Host(Host(11, 0, false, 900f - i * 10f, true, "idle"), i * 0.25f, 100 + i, false);
        Absent(st, 3f, 200, false);
        st.CloseStages("loop-exit");
        return st;
    }

    // Instant removal while the room is already cleared, health flat: the room branch alone must accept.
    private static RealPlayProbe.BashelliskObservationState ScenarioHoldOnly()
    {
        RealPlayProbe.BashelliskObservationState st = new RealPlayProbe.BashelliskObservationState();
        st.Product = "1a02f823(synthetic-hold-only)"; st.Role = "A"; st.Room = "BashelliskRoom01@(1, 2)";
        st.FixtureHealth(100f);
        for (int i = 0; i < 6; i++) st.Host(Host(11, 0, false, 900f, true, "idle"), i * 0.25f, 100 + i, false);
        Absent(st, 3f, 200, true);
        st.CloseStages("loop-exit");
        return st;
    }

    // Instant removal with no death evidence at all (health flat, room not cleared): must be rejected.
    private static RealPlayProbe.BashelliskObservationState ScenarioNoEvidence()
    {
        RealPlayProbe.BashelliskObservationState st = new RealPlayProbe.BashelliskObservationState();
        st.Product = "1a02f823(synthetic-no-evidence)"; st.Role = "A"; st.Room = "BashelliskRoom01@(1, 2)";
        st.FixtureHealth(100f);
        for (int i = 0; i < 6; i++) st.Host(Host(11, 0, false, 900f, true, "idle"), i * 0.25f, 100 + i, false);
        Absent(st, 3f, 200, false);
        st.CloseStages("wallclock-fallback");
        return st;
    }

    // Instant removal with NO health samples at all (the observer never saw a healthHaver), while the
    // room is already cleared: health data being absent must NOT be turned into a death inference.
    private static RealPlayProbe.BashelliskObservationState ScenarioNoHealth()
    {
        RealPlayProbe.BashelliskObservationState st = new RealPlayProbe.BashelliskObservationState();
        st.Product = "1a02f823(synthetic-no-health)"; st.Role = "A"; st.Room = "BashelliskRoom01@(1, 2)";
        for (int i = 0; i < 6; i++)
        {
            RealPlayProbe.BashelliskHostSample h = Host(11, 0, false, 0f, true, "idle");
            h.HasHealth = false;
            st.Host(h, i * 0.25f, 100 + i, false);
        }
        Absent(st, 3f, 200, true);
        st.CloseStages("wallclock-fallback");
        return st;
    }

    // Simulates a window that is torn down before any close ran: nothing may look like a close.
    private static RealPlayProbe.BashelliskObservationState ScenarioKilled()
    {
        RealPlayProbe.BashelliskObservationState st = ScenarioHoldOnly();
        st.ClosedStages = false;
        st.CloseReason = "";
        st.DeathClosed = false;
        st.FightSeconds = -1f; st.DeathSeconds = -1f; st.RetireSeconds = -1f;
        return st;
    }

    // Fallback that fires without an accepted edge must be labelled, never passed off as a normal close.
    private static RealPlayProbe.BashelliskObservationState ScenarioFallbackZero()
    {
        RealPlayProbe.BashelliskObservationState st = ScenarioHoldOnly();
        st.FallbackAfterSeconds = 0f;
        st.ClosedStages = false;
        st.CloseReason = "";
        st.CloseStages("wallclock-fallback");
        return st;
    }

    private static string N4(RealPlayProbe.BashelliskObservationState st)
    {
        string n1, n2, n3, n4, n5, notes;
        st.Summarize(out n1, out n2, out n3, out n4, out n5, out notes);
        return n4;
    }

    private static string Notes(RealPlayProbe.BashelliskObservationState st)
    {
        string n1, n2, n3, n4, n5, notes;
        st.Summarize(out n1, out n2, out n3, out n4, out n5, out notes);
        return notes;
    }

    public static int Main(string[] args)
    {
        bool omitSegments = false, omitPickups = false, omitStreams = false, omitHealth = false, simulateKill = false;
        foreach (string a in args)
        {
            if (a == "--omit-segments") omitSegments = true;
            if (a == "--omit-pickups") omitPickups = true;
            if (a == "--omit-streams") omitStreams = true;
            if (a == "--omit-fixture-health") omitHealth = true;
            if (a == "--simulate-kill") simulateKill = true;
        }
        if (simulateKill)
        {
            // N1 direction: a window torn down before any close must show no numbers at all.
            string killedNotes = Notes(ScenarioKilled());
            Console.WriteLine("SELFCHECK-KILLED-NOTES " + killedNotes);
            Console.WriteLine(killedNotes.Contains("stageSeconds=null") && killedNotes.Contains("closeReason=MISSING(close)")
                ? "SELFCHECK-NEG-PASS" : "SELFCHECK-NEG-FAIL");
            return killedNotes.Contains("stageSeconds=null") ? 0 : 1;
        }
        RealPlayProbe.BashelliskObservationState st = ScenarioFull(omitSegments, omitPickups, omitStreams, omitHealth);
        string n1, n2, n3, n4, n5, notes;
        st.Summarize(out n1, out n2, out n3, out n4, out n5, out notes);
        Console.WriteLine("SELFCHECK-N1 " + n1);
        Console.WriteLine("SELFCHECK-N2 " + n2);
        Console.WriteLine("SELFCHECK-N3 " + n3);
        Console.WriteLine("SELFCHECK-N4 " + n4);
        Console.WriteLine("SELFCHECK-N5 " + n5);
        Console.WriteLine("SELFCHECK-NOTES " + notes);
        Console.WriteLine("SELFCHECK-STATUS " + st.PendingStatus);
        RealPlayProbe.BashelliskObservationState hpOnly = ScenarioHpOnly();
        RealPlayProbe.BashelliskObservationState holdOnly = ScenarioHoldOnly();
        RealPlayProbe.BashelliskObservationState noEv = ScenarioNoEvidence();
        RealPlayProbe.BashelliskObservationState noHealth = ScenarioNoHealth();
        RealPlayProbe.BashelliskObservationState killed = ScenarioKilled();
        RealPlayProbe.BashelliskObservationState fbZero = ScenarioFallbackZero();
        string goneN4 = N4(ScenarioDeathAfterReplicaGone());
        Console.WriteLine("SELFCHECK-REPLICA-GONE-N4 " + goneN4);
        Console.WriteLine("SELFCHECK-HPONLY-N4 " + N4(hpOnly));
        Console.WriteLine("SELFCHECK-HPONLY-NOTES " + Notes(hpOnly));
        Console.WriteLine("SELFCHECK-HOLDONLY-N4 " + N4(holdOnly));
        Console.WriteLine("SELFCHECK-NOEV-N4 " + N4(noEv));
        Console.WriteLine("SELFCHECK-NOEV-NOTES " + Notes(noEv));
        Console.WriteLine("SELFCHECK-NOHEALTH-N4 " + N4(noHealth));
        Console.WriteLine("SELFCHECK-KILLED-NOTES " + Notes(killed));
        Console.WriteLine("SELFCHECK-FALLBACKZERO-NOTES " + Notes(fbZero));
        if (!omitSegments && !omitPickups && !omitStreams && !omitHealth)
        {
            string[] names = new string[] {
                "n1-intro", "n2-segments", "n3-feed", "n4-death", "n5-retire", "notes-stages", "notes-fixture-health",
                "notes-inpostkillhold", "hp-only-accepted", "hold-only-accepted", "no-evidence-rejected", "no-health-data-rejected",
                "close-reason-loop-exit", "death-closed-by-edge", "death-pending-without-edge", "fallback-labelled", "killed-window-not-closed",
                "death-stream-observed-after-replica-gone",
                "death-view-segment-peak-read", "replica-part-peak-not-faked",
                "death-view-objects-required" };
            bool[] values = new bool[] {
                n1.Contains("seen=1") && n1.Contains("clientPhases=3"),
                n2.Contains("max=5") && n2.Contains("growEvents="),
                n3.Contains("pickupMax=1") && n3.Contains("feedCompleted=1"),
                n4.Contains("hostDeath=1") && n4.Contains("terminal=1"),
                n5.Contains("hostRetired=1") && n5.Contains("clientRetired=1"),
                notes.Contains("stageSeconds={fight=2.0,death=4.0") && notes.Contains("closeReason=loop-exit") && notes.Contains("summarize-reason=loop-exit"),
                notes.Contains("fixtureHealthTopLevel=100.0"),
                notes.Contains("inPostKillHold="),
                N4(hpOnly).Contains("hostDeath=1") && N4(hpOnly).Contains("deathEdgeInferred=1"),
                N4(holdOnly).Contains("hostDeath=1") && N4(holdOnly).Contains("deathEdgeInferred=1"),
                N4(noEv).Contains("present-disappeared-without-death-evidence") && Notes(noEv).Contains("deathChain=pending"),
                N4(noHealth).Contains("present-disappeared-without-death-evidence"),
                Notes(hpOnly).Contains("closeReason=loop-exit") && Notes(holdOnly).Contains("closeReason=loop-exit"),
                Notes(hpOnly).Contains("deathChain=closed-by-death-edge") && Notes(hpOnly).Contains("death=") && !Notes(hpOnly).Contains("death=-1(reason=no-edge)"),
                Notes(noEv).Contains("death=-1(reason=no-edge)") && Notes(noEv).Contains("deathChain=pending"),
                Notes(fbZero).Contains("closeReason=wallclock-fallback") && !Notes(fbZero).Contains("death=-1(reason=no-edge)"),
                Notes(killed).Contains("stageSeconds=null") && Notes(killed).Contains("closeReason=MISSING(close)"),
                goneN4.Contains("clientDeath=1") && goneN4.Contains("clientDeathStreams=1")
                    && goneN4.Contains("views=1") && goneN4.Contains("closed=1") && goneN4.Contains("terminal=1"),
                // Per-segment death presentation must come from the death view's own scene
                // objects, not from the replica (which the death view destroys).
                goneN4.Contains("clientDeathPartPeak=7") && goneN4.Contains("clientDeathEffectPeak=2"),
                // The old fact only existed while the replica was alive, which the death view
                // makes impossible; it must now say so instead of pretending to be zero.
                goneN4.Contains("clientReplicaPartsAtDeath=unobserved(phase-absent:replica-destroyed-by-death-view)"),
                // Negative control: a death stream with no death-view objects cannot satisfy the
                // per-segment claim, and must report absence rather than 0.
                N4(ScenarioDeathStreamWithoutViewObjects()).Contains("clientDeathPartPeak=unobserved(phase-absent:no-death-view-parts)")
            };
            string failed = "";
            int checkedCount = 0;
            for (int i = 0; i < names.Length; i++)
            {
                checkedCount++;
                if (!values[i]) failed += (failed.Length == 0 ? "" : ",") + names[i];
            }
            Console.WriteLine("OBSERVATION-GATE-CHECKS checked=" + checkedCount + " failed=[" + failed + "]");
            Console.WriteLine(failed.Length == 0 ? "SELFCHECK-PASS" : "SELFCHECK-FAIL");
            return failed.Length == 0 ? 0 : 1;
        }
        bool detected = (omitHealth && notes.Contains("MISSING(fixture-health)"))
            || (omitSegments && n2.Contains("MISSING(segments)"))
            || (omitPickups && n3.Contains("MISSING(pickups)"))
            || (omitStreams && n4.Contains("MISSING(death-streams)"));
        Console.WriteLine(detected ? "SELFCHECK-NEG-PASS" : "SELFCHECK-NEG-FAIL");
        return detected ? 0 : 1;
    }
}
