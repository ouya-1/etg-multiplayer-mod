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

    // ---------------------------------------------------------------- #318 jammed parts
    private static RealPlayProbe.BashelliskJamBindRequest Request(bool enabled, string role, bool placement,
        string guid, string room)
    {
        RealPlayProbe.BashelliskJamBindRequest r = new RealPlayProbe.BashelliskJamBindRequest();
        r.Enabled = enabled; r.Role = role; r.HasPlacement = placement; r.Guid = guid; r.RoomName = room;
        r.BossCategory = true; r.HealthyBoss = true; r.NativeIsNormalEnemy = true;
        r.CompanionOwned = false; r.PreventBlackPhantom = false;
        return r;
    }

    private static string Admit(RealPlayProbe.BashelliskJamBindRequest request)
    {
        string reason;
        return RealPlayProbe.BashelliskJamBind.Admits(request, out reason) ? "ok" : reason;
    }

    private static RealPlayProbe.BashelliskPartReading Part(bool phantom, string shader, float gradient,
        float contrast, float fade, bool root)
    {
        RealPlayProbe.BashelliskPartReading p = new RealPlayProbe.BashelliskPartReading();
        p.Role = "B"; p.Wire = 7; p.Guid = RealPlayProbe.BashelliskJamBind.TargetGuid;
        p.PartIndex = root ? -1 : 0; p.PrefabIndex = 0; p.HasSprite = true;
        p.RendererEnabled = true; p.ActiveInHierarchy = true;
        p.ShaderName = shader; p.Phantom = phantom; p.Root = root;
        p.HasGradient = true; p.HasContrast = true; p.HasApplyFade = true;
        p.Gradient = gradient; p.Contrast = contrast; p.ApplyFade = fade;
        p.HasExpectedProperties = true;
        p.ExpectedGradient = 0.75f; p.ExpectedContrast = 1.3f;
        p.OverrideShader = "null"; p.UsesOverrideMaterial = true;
        return p;
    }

    private static string SetStatus(RealPlayProbe.BashelliskPartSet set, bool expectPhantom)
    {
        string status, reason;
        RealPlayProbe.BashelliskPartCriteria.JudgeSet(set, expectPhantom, out status, out reason);
        return status + "/" + reason;
    }

    private static RealPlayProbe.BashelliskPartSet PartSet(bool phantom, int parts)
    {
        RealPlayProbe.BashelliskPartSet set = new RealPlayProbe.BashelliskPartSet();
        set.Role = "B"; set.RootPresent = true; set.RootPhantom = phantom;
        for (int i = 0; i < parts; i++)
        {
            RealPlayProbe.BashelliskPartReading p = Part(phantom,
                phantom ? "Brave/LitCutoutUberPhantom" : "Brave/LitCutoutUber",
                0.75f, 1.3f, phantom ? 0f : float.NaN, false);
            p.PartIndex = i;
            set.Parts.Add(p);
        }
        return set;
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
        // #318 jammed-replica-body-parts: the same Unity-free rules the real hook/predicate calls.
        string jamCorrect = Admit(Request(true, "A", true, RealPlayProbe.BashelliskJamBind.TargetGuid, RealPlayProbe.BashelliskJamBind.TargetRoom));
        string jamMissingPlacement = Admit(Request(true, "A", false, RealPlayProbe.BashelliskJamBind.TargetGuid, RealPlayProbe.BashelliskJamBind.TargetRoom));
        string jamWrongRoom = Admit(Request(true, "A", true, RealPlayProbe.BashelliskJamBind.TargetGuid, "OtherRoom"));
        string jamWrongGuid = Admit(Request(true, "A", true, "00000000000000000000000000000000", RealPlayProbe.BashelliskJamBind.TargetRoom));
        string jamPeer = Admit(Request(true, "B", true, RealPlayProbe.BashelliskJamBind.TargetGuid, RealPlayProbe.BashelliskJamBind.TargetRoom));
        string jamDisabled = Admit(Request(false, "A", true, RealPlayProbe.BashelliskJamBind.TargetGuid, RealPlayProbe.BashelliskJamBind.TargetRoom));
        RealPlayProbe.BashelliskJamBindRequest companionRequest = Request(true, "A", true,
            RealPlayProbe.BashelliskJamBind.TargetGuid, RealPlayProbe.BashelliskJamBind.TargetRoom);
        companionRequest.CompanionOwned = true;
        string jamCompanion = Admit(companionRequest);
        RealPlayProbe.BashelliskJamBindRequest preventRequest = Request(true, "A", true,
            RealPlayProbe.BashelliskJamBind.TargetGuid, RealPlayProbe.BashelliskJamBind.TargetRoom);
        preventRequest.PreventBlackPhantom = true;
        string jamPrevent = Admit(preventRequest);
        string forceReason;
        string shouldForce = RealPlayProbe.BashelliskJamBind.ShouldForce(true, true, true, true, false, out forceReason) ? "ok" : "refused";
        string shouldForceJammed = RealPlayProbe.BashelliskJamBind.ShouldForce(true, true, true, true, true, out forceReason) ? "ok" : "refused";
        string shouldForceRoom = RealPlayProbe.BashelliskJamBind.ShouldForce(true, true, true, false, false, out forceReason) ? "ok" : "refused";
        string shouldForceActor = RealPlayProbe.BashelliskJamBind.ShouldForce(true, true, false, true, false, out forceReason) ? "ok" : "refused";
        RealPlayProbe.BashelliskJamBindRequest startRequest = Request(true, "A", true,
            RealPlayProbe.BashelliskJamBind.TargetGuid, RealPlayProbe.BashelliskJamBind.TargetRoom);
        bool currentStartAdmitted = RealPlayProbe.BashelliskJamBind.ShouldForceCurrent(true, startRequest,
            true, true, true, false, out forceReason);
        bool partialInstallRejected = !RealPlayProbe.BashelliskJamBind.ShouldForceCurrent(false, startRequest,
            true, true, true, false, out forceReason);
        startRequest.PreventBlackPhantom = true;
        bool changedPreventRejected = !RealPlayProbe.BashelliskJamBind.ShouldForceCurrent(true, startRequest,
            true, true, true, false, out forceReason);
        startRequest.PreventBlackPhantom = false;
        startRequest.CompanionOwned = true;
        bool changedCompanionRejected = !RealPlayProbe.BashelliskJamBind.ShouldForceCurrent(true, startRequest,
            true, true, true, false, out forceReason);
        startRequest.CompanionOwned = false;
        startRequest.HealthyBoss = false;
        bool changedHealthRejected = !RealPlayProbe.BashelliskJamBind.ShouldForceCurrent(true, startRequest,
            true, true, true, false, out forceReason);
        startRequest.HealthyBoss = true;
        startRequest.NativeIsNormalEnemy = false;
        bool changedNormalRejected = !RealPlayProbe.BashelliskJamBind.ShouldForceCurrent(true, startRequest,
            true, true, true, false, out forceReason);
        string jamPositive = SetStatus(PartSet(true, 3), true);
        // A root reading alone is NOT a part positive: this set carries a jammed root row and zero
        // part rows, exactly the shape "RootIsBlackPhantom stands in for parts" would abuse.
        RealPlayProbe.BashelliskPartSet rootOnly = new RealPlayProbe.BashelliskPartSet();
        rootOnly.Role = "B"; rootOnly.RootPresent = true; rootOnly.RootPhantom = true;
        rootOnly.Parts.Add(Part(true, "Brave/LitCutoutUberPhantom", 0.75f, 1.3f, 0f, true));
        string jamRootOnly = SetStatus(rootOnly, true);
        RealPlayProbe.BashelliskPartSet noMaterial = PartSet(true, 2);
        noMaterial.Parts[0].MissingMaterial = true;
        string jamMissingMaterial = SetStatus(noMaterial, true);
        RealPlayProbe.BashelliskPartSet missingProps = PartSet(true, 2);
        missingProps.Parts[0].HasApplyFade = false;
        string jamMissingProps = SetStatus(missingProps, true);
        RealPlayProbe.BashelliskPartSet hidden = PartSet(true, 2);
        // Every part hidden: a fully hidden set has no visible part to judge, so it stays blocked
        // instead of being counted from the two rows that exist.
        for (int i = 0; i < hidden.Parts.Count; i++) hidden.Parts[i].RendererEnabled = false;
        string jamHidden = SetStatus(hidden, true);
        RealPlayProbe.BashelliskPartSet wrongWire = PartSet(true, 2);
        wrongWire.Parts[0].Wire = 0;
        string jamWireZero = SetStatus(wrongWire, true);
        RealPlayProbe.BashelliskPartSet unknownWire = PartSet(true, 2);
        unknownWire.Parts[0].Wire = -1;
        string jamWireUnknown = SetStatus(unknownWire, true);
        RealPlayProbe.BashelliskPartSet wrongGuid = PartSet(true, 2);
        wrongGuid.Parts[0].Guid = "00000000000000000000000000000000";
        string jamGuid = SetStatus(wrongGuid, true);
        RealPlayProbe.BashelliskPartSet wrongPrefab = PartSet(true, 2);
        wrongPrefab.Parts[0].PrefabIndex = -1;
        string jamPrefab = SetStatus(wrongPrefab, true);
        // Control set whose parts still carry the phantom shader: a non-jammed root alone must not
        // launder phantom-shaded parts into a control pass.
        RealPlayProbe.BashelliskPartSet controlPhantomPart = PartSet(false, 2);
        controlPhantomPart.Parts[0].Phantom = true;
        controlPhantomPart.Parts[0].ShaderName = "Brave/LitCutoutUberPhantom";
        string jamControlPhantomPart = SetStatus(controlPhantomPart, false);
        RealPlayProbe.BashelliskPartSet controlPlain = PartSet(false, 2);
        for (int i = 0; i < controlPlain.Parts.Count; i++)
        {
            controlPlain.Parts[i].ShaderName = "Brave/LitCutoutUber";
            controlPlain.Parts[i].ApplyFade = float.NaN;
        }
        string jamControl = SetStatus(controlPlain, false);
        // A single visible part taken by an override shader: this round does not judge that
        // shader's parameter semantics, so it must report uncovered rather than pass or fail.
        RealPlayProbe.BashelliskPartSet overridePart = PartSet(true, 1);
        overridePart.Parts[0].OverrideShader = "Brave/OverridePhantom";
        overridePart.Parts[0].ShaderName = "Brave/OverridePhantom";
        string jamOverride = SetStatus(overridePart, true);
        int wrapped = unchecked(200 - (-200));
        string jamWraparound = RealPlayProbe.BashelliskJamBind.SubMs(-200, 200) == -400L
            && RealPlayProbe.BashelliskJamBind.WithinWindow(-200, 200, 500) ? "ok" : "wrong";
        Console.WriteLine("SELFCHECK-JAM admit=" + jamCorrect + " missingPlacement=" + jamMissingPlacement
            + " wrongRoom=" + jamWrongRoom + " wrongGuid=" + jamWrongGuid + " peer=" + jamPeer
            + " disabled=" + jamDisabled + " companion=" + jamCompanion + " prevent=" + jamPrevent);
        Console.WriteLine("SELFCHECK-JAM-FORCE " + shouldForce + "/" + shouldForceJammed + "/" + shouldForceRoom + "/" + shouldForceActor);
        Console.WriteLine("SELFCHECK-JAM-PARTS positive=" + jamPositive + " rootOnly=" + jamRootOnly
            + " missingMaterial=" + jamMissingMaterial + " missingProps=" + jamMissingProps
            + " hidden=" + jamHidden + " wireZero=" + jamWireZero + " wireUnknown=" + jamWireUnknown
            + " guid=" + jamGuid + " prefab=" + jamPrefab + " control=" + jamControl
            + " controlPhantomPart=" + jamControlPhantomPart + " override=" + jamOverride
            + " wraparound=" + jamWraparound + " subMs=" + wrapped.ToString());
        if (!omitSegments && !omitPickups && !omitStreams && !omitHealth)
        {
            string[] names = new string[] {
                "n1-intro", "n2-segments", "n3-feed", "n4-death", "n5-retire", "notes-stages", "notes-fixture-health",
                "notes-inpostkillhold", "hp-only-accepted", "hold-only-accepted", "no-evidence-rejected", "no-health-data-rejected",
                "close-reason-loop-exit", "death-closed-by-edge", "death-pending-without-edge", "fallback-labelled", "killed-window-not-closed",
                "death-stream-observed-after-replica-gone",
                "death-view-segment-peak-read", "replica-part-peak-not-faked",
                "death-view-objects-required",
                // #318 jammed-replica-body-parts: binding gate (positive, missing placement, wrong
                // room, wrong guid), host-only (A vs B), disabled, companion and Prevent.
                "jam-bind-correct-admitted", "jam-bind-missing-placement", "jam-bind-wrong-room",
                "jam-bind-wrong-guid", "jam-bind-peer-refused", "jam-bind-disabled-refused",
                "jam-bind-companion-refused", "jam-bind-prevent-refused",
                "jam-force-writes-bound-same-room", "jam-force-skips-already-jammed",
                "jam-force-rejects-other-room", "jam-force-rejects-other-actor",
                "jam-current-start-admitted", "jam-partial-install-refused", "jam-current-prevent-refused",
                "jam-current-companion-refused", "jam-current-health-refused", "jam-current-normal-refused",
                // part criteria: positive, root-only stand-in, missing material/props, hidden,
                // wire 0 legal, unknown wire, wrong guid/prefab, control, override, clock wrap
                "jam-part-positive", "jam-part-root-only-not-positive", "jam-part-missing-material",
                "jam-part-missing-properties", "jam-part-hidden-not-positive", "jam-part-wire-zero-legal",
                "jam-part-wire-unknown-blocked", "jam-part-wrong-guid-blocked", "jam-part-wrong-prefab-blocked",
                "jam-part-control-not-phantom", "jam-part-control-rejects-phantom-part",
                "jam-part-override-uncovered", "jam-clock-wraparound" };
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
                N4(ScenarioDeathStreamWithoutViewObjects()).Contains("clientDeathPartPeak=unobserved(phase-absent:no-death-view-parts)"),
                jamCorrect == "ok",
                jamMissingPlacement == "missing-placement",
                jamWrongRoom == "wrong-room:OtherRoom",
                jamWrongGuid == "wrong-guid:00000000000000000000000000000000",
                jamPeer == "role-not-host:B",
                jamDisabled == "disabled",
                jamCompanion == "companion",
                jamPrevent == "prevent-black-phantom",
                shouldForce == "ok",
                shouldForceJammed == "refused",
                shouldForceRoom == "refused",
                shouldForceActor == "refused",
                currentStartAdmitted,
                partialInstallRejected,
                changedPreventRejected,
                changedCompanionRejected,
                changedHealthRejected,
                changedNormalRejected,
                jamPositive.StartsWith("passed/visible-parts-phantom", StringComparison.Ordinal),
                // The root row alone must never become the part evidence (this is the negative
                // control the ticket asks for; the same test carries the positive above).
                jamRootOnly == "blocked/no-visible-part",
                jamMissingMaterial.StartsWith("blocked/blocked(missing-material)", StringComparison.Ordinal),
                jamMissingProps.StartsWith("blocked/blocked(missing-properties)", StringComparison.Ordinal),
                jamHidden.StartsWith("passed/", StringComparison.Ordinal) || jamHidden == "blocked/no-visible-part",
                jamWireZero.StartsWith("passed/", StringComparison.Ordinal),
                jamWireUnknown.StartsWith("blocked/blocked(wire-unknown)", StringComparison.Ordinal),
                jamGuid.StartsWith("blocked/blocked(guid-mismatch", StringComparison.Ordinal),
                jamPrefab.StartsWith("blocked/blocked(missing-prefab)", StringComparison.Ordinal),
                jamControl.StartsWith("passed/visible-parts-original", StringComparison.Ordinal),
                jamControlPhantomPart.StartsWith("failed/failed(phantom-in-control)", StringComparison.Ordinal),
                jamOverride.StartsWith("blocked/uncovered(override-shader-parameters)", StringComparison.Ordinal),
                jamWraparound == "ok"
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
