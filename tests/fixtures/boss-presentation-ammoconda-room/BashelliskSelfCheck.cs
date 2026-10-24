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

    // M3c2: the live boss is destroyed the same frame its health hits zero, so the observer must
    // infer the death edge from a present->absent transition after positive health.
    private static RealPlayProbe.BashelliskObservationState ScenarioRemoval(bool omitSegments)
    {
        RealPlayProbe.BashelliskObservationState st = new RealPlayProbe.BashelliskObservationState();
        st.Product = "1a02f823(synthetic-removal)"; st.Role = "A"; st.Room = "BashelliskRoom01@(1, 2)";
        st.Intro(true, 100, 400, 3, 2);
        st.FixtureHealth(100f);
        for (int i = 0; i < 6; i++)
        {
            RealPlayProbe.BashelliskHostSample h = Host(11 + (i >= 3 ? 1 : 0), i, false, 900f - i * 10f, true, "idle");
            if (omitSegments) h.HasSegments = false;
            st.Host(h, i * 0.25f, 100, false);
        }
        RealPlayProbe.BashelliskHostSample absent = new RealPlayProbe.BashelliskHostSample();
        absent.BossPresent = false;
        st.Host(absent, 3f, 200, true);
        st.Client(new RealPlayProbe.BashelliskClientSample(), 3f);
        st.CloseStages();
        return st;
    }

    // Guard scenario: the actor disappears with NO death evidence (steady health, room not cleared).
    // The observer must refuse the death edge instead of recording a kill.
    private static RealPlayProbe.BashelliskObservationState ScenarioNoEvidence()
    {
        RealPlayProbe.BashelliskObservationState st = new RealPlayProbe.BashelliskObservationState();
        st.Product = "1a02f823(synthetic-no-evidence)"; st.Role = "A"; st.Room = "BashelliskRoom01@(1, 2)";
        st.Intro(true, 100, 400, 3, 2);
        st.FixtureHealth(100f);
        for (int i = 0; i < 6; i++) st.Host(Host(11, 0, false, 900f, true, "idle"), i * 0.25f, 100 + i, false);
        RealPlayProbe.BashelliskHostSample absent = new RealPlayProbe.BashelliskHostSample();
        absent.BossPresent = false;
        st.Host(absent, 3f, 200, false);
        st.CloseStages();
        return st;
    }

    public static int Main(string[] args)
    {
        bool omitSegments = false, omitPickups = false, omitStreams = false, omitHealth = false;
        foreach (string a in args)
        {
            if (a == "--omit-segments") omitSegments = true;
            if (a == "--omit-pickups") omitPickups = true;
            if (a == "--omit-streams") omitStreams = true;
            if (a == "--omit-fixture-health") omitHealth = true;
        }
        RealPlayProbe.BashelliskObservationState st = new RealPlayProbe.BashelliskObservationState();
        st.Product = "1a02f823(synthetic)"; st.Role = "A"; st.Room = "BashelliskRoom01@(1, 2)";
        st.Intro(true, 100, 400, 3, 2);
        if (!omitHealth) st.FixtureHealth(100f);
        for (int i = 0; i < 8; i++)
        {
            RealPlayProbe.BashelliskHostSample h = Host(3 + (i >= 4 ? 2 : 0), i >= 3 ? 1 : 0, i == 3 || i == 4, 100f - i * 10f, true, "intro");
            if (omitSegments) h.HasSegments = false;
            if (omitPickups) h.HasPickups = false;
            st.Host(h, i * 0.25f, 100, false);
        }
        for (int i = 0; i < 6; i++)
        {
            RealPlayProbe.BashelliskHostSample h = Host(5 - i, 0, false, 0f, i == 0, "death");
            if (omitSegments) h.HasSegments = false;
            if (omitPickups) h.HasPickups = false;
            st.Host(h, 2f + i * 0.3f, 100, false);
        }
        for (int i = 0; i < 8; i++)
        {
            RealPlayProbe.BashelliskClientSample c = Client(i < 6, 3, i < 3 ? 3 : 5, i < 4, i >= 4 ? 1 : 0, i >= 5 ? 1 : 0, i >= 5);
            if (omitStreams) c.HasDeathStreams = false;
            st.Client(c, 3f + i * 0.3f);
        }
        RealPlayProbe.BashelliskHostSample absent = new RealPlayProbe.BashelliskHostSample();
        absent.BossPresent = false;
        st.Host(absent, 6f, 200, true);
        RealPlayProbe.BashelliskClientSample gone = new RealPlayProbe.BashelliskClientSample();
        gone.ReplicaPresent = false;
        st.Client(gone, 6f);
        st.CloseStages();
        string n1, n2, n3, n4, n5, notes;
        st.Summarize(out n1, out n2, out n3, out n4, out n5, out notes);
        Console.WriteLine("SELFCHECK-N1 " + n1);
        Console.WriteLine("SELFCHECK-N2 " + n2);
        Console.WriteLine("SELFCHECK-N3 " + n3);
        Console.WriteLine("SELFCHECK-N4 " + n4);
        Console.WriteLine("SELFCHECK-N5 " + n5);
        Console.WriteLine("SELFCHECK-NOTES " + notes);
        Console.WriteLine("SELFCHECK-STATUS " + st.PendingStatus);
        RealPlayProbe.BashelliskObservationState rem = ScenarioRemoval(omitSegments);
        string rn1, rn2, rn3, rn4, rn5, rnotes;
        rem.Summarize(out rn1, out rn2, out rn3, out rn4, out rn5, out rnotes);
        Console.WriteLine("SELFCHECK-REMOVAL-N4 " + rn4);
        Console.WriteLine("SELFCHECK-REMOVAL-NOTES " + rnotes);
        RealPlayProbe.BashelliskObservationState nev = ScenarioNoEvidence();
        string vn1, vn2, vn3, vn4, vn5, vnotes;
        nev.Summarize(out vn1, out vn2, out vn3, out vn4, out vn5, out vnotes);
        Console.WriteLine("SELFCHECK-NOEV-N4 " + vn4);
        Console.WriteLine("SELFCHECK-NOEV-NOTES " + vnotes);
        if (!omitSegments && !omitPickups && !omitStreams && !omitHealth)
        {
            bool ok = n1.Contains("seen=1") && n1.Contains("clientPhases=3")
                && n2.Contains("max=5") && n2.Contains("growEvents=")
                && n3.Contains("pickupMax=1") && n3.Contains("feedCompleted=1")
                && n4.Contains("hostDeath=1") && n4.Contains("gone=") && n4.Contains("terminal=1")
                && n5.Contains("hostRetired=1") && n5.Contains("clientRetired=1")
                && notes.Contains("stageSeconds={fight=") && notes.Contains("fixtureHealthTopLevel=100.0")
                && rn4.Contains("hostDeath=1") && rn4.Contains("deathEdgeInferred=1")
                && vn4.Contains("present-disappeared-without-death-evidence");
            string[] names = new string[] { "n1-intro", "n2-segments", "n3-feed", "n4-death", "n5-retire", "notes-stages", "notes-fixture-health", "removal-death-edge", "no-evidence-rejected" };
            bool[] values = new bool[] {
                n1.Contains("seen=1") && n1.Contains("clientPhases=3"),
                n2.Contains("max=5") && n2.Contains("growEvents="),
                n3.Contains("pickupMax=1") && n3.Contains("feedCompleted=1"),
                n4.Contains("hostDeath=1") && n4.Contains("gone=") && n4.Contains("terminal=1"),
                n5.Contains("hostRetired=1") && n5.Contains("clientRetired=1"),
                notes.Contains("stageSeconds={fight="),
                notes.Contains("fixtureHealthTopLevel=100.0"),
                rn4.Contains("hostDeath=1") && rn4.Contains("deathEdgeInferred=1"),
                vn4.Contains("present-disappeared-without-death-evidence")
            };
            string failed = "";
            int checkedCount = 0;
            for (int i = 0; i < names.Length; i++)
            {
                checkedCount++;
                if (!values[i]) failed += (failed.Length == 0 ? "" : ",") + names[i];
            }
            Console.WriteLine("OBSERVATION-GATE-CHECKS checked=" + checkedCount + " failed=[" + failed + "]");
            Console.WriteLine(ok && failed.Length == 0 ? "SELFCHECK-PASS" : "SELFCHECK-FAIL");
            return (ok && failed.Length == 0) ? 0 : 1;
        }
        bool detected = (omitHealth && notes.Contains("MISSING(fixture-health)"))
            || (omitSegments && n2.Contains("MISSING(segments)"))
            || (omitPickups && n3.Contains("MISSING(pickups)"))
            || (omitStreams && n4.Contains("MISSING(death-streams)"));
        Console.WriteLine(detected ? "SELFCHECK-NEG-PASS" : "SELFCHECK-NEG-FAIL");
        return detected ? 0 : 1;
    }
}
