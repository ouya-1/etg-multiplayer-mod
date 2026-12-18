// g138 offline contract harness for the #33 BashelliskSideWave1/WaveBullet fixture arena.
//
// It is compiled by etg-test-lab/offline/Gameplay/test_projectile_instance_arena.ps1 with the real arena source
// (etg-test-lab/offline/Gameplay/RealPlayProjectileInstanceArena.cs, -define:ETGM_ARENA_PLAN_ONLY) plus this file, and runs
// two groups of checks:
//
//   1. plan contract - the frozen instance gate, identity, geometry (size / open floor / exits) and
//      lane clearance run as real code against the real source. Two independent evaluations stand in
//      for the two peers, so "both ends hold the same identity" is checked as a property, not by
//      reading a comment.
//   2. source contract - the fixture/runner/wrapper wiring is extracted from the real files on disk:
//      when the arena identity is created relative to the product layout, that a wrong instance is
//      refused, that a requested-but-broken arena fails instead of falling back, and that ownership
//      and release stay inside the fixture helper.
//
// What this can never claim: that Unity built the room, that the native generator placed it, or that
// #33 motion passed. Those need the two-peer native run; this file only proves the offline contract
// and the static wiring, and it is deliberately executable so a mutated input fails here instead of
// being described in prose. The script compiles mutated copies of the same real sources as negative
// controls and requires the named checks below to fail.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

public static class ProjectileInstanceArenaTests
{
    private static int checks;
    private static int failures;
    private static readonly List<string> failed = new List<string>();

    public static int Main(string[] args)
    {
        try
        {
            PlanContract();
            CleanupContract();
            CleanupMethodContract();
            if (args == null || args.Length == 0)
            {
                Console.WriteLine("NOTE source contract skipped (plan-only invocation)");
            }
            else if (args.Length == 5)
            {
                SourceContract(args[0], args[1], args[2], args[3], args[4]);
            }
            else
            {
                Check(false, "harness-arguments", "expected zero arguments (plan only) or five source paths, got " + args.Length);
            }
        }
        catch (Exception error)
        {
            failures++;
            failed.Add("harness-exception");
            Console.WriteLine("FAIL harness-exception = " + error);
        }
        Console.WriteLine("ARENA-CONTRACT checks=" + checks.ToString() + " failures=" + failures.ToString()
            + " failed=" + string.Join(",", failed.ToArray()));
        return failures == 0 ? 0 : 1;
    }

    private static void Check(bool passed, string name, string detail)
    {
        checks++;
        if (passed)
        {
            Console.WriteLine("PASS " + name);
            return;
        }
        failures++;
        failed.Add(name);
        Console.WriteLine("FAIL " + name + " = " + detail);
    }

    private static void PlanContract()
    {
        string failure = null;
        Check(ProjectileInstanceArenaPlan.Validate(out failure), "plan-validates",
            "Validate failed: " + (failure == null ? "<none>" : failure));
        Check(ProjectileInstanceArenaPlan.InstanceId == "bashellisk-side-wave", "plan-frozen-instance-id",
            "InstanceId=" + ProjectileInstanceArenaPlan.InstanceId);
        Check(ProjectileInstanceArenaPlan.RequestArgument == "-etgm-projectile-arena"
            && ProjectileInstanceArenaPlan.RequestedValue == "true", "plan-frozen-request-argument",
            "argument=" + ProjectileInstanceArenaPlan.RequestArgument + " value=" + ProjectileInstanceArenaPlan.RequestedValue);

        // Default off: anything that is not exactly the admitted value keeps the arena off. `TRUE`
        // is rejected on purpose - the runner passes the lower-case literal and the game side must
        // not be widened by culture/case rules.
        Check(!ProjectileInstanceArenaPlan.IsRequested(null)
            && !ProjectileInstanceArenaPlan.IsRequested("")
            && !ProjectileInstanceArenaPlan.IsRequested("false")
            && !ProjectileInstanceArenaPlan.IsRequested("0")
            && !ProjectileInstanceArenaPlan.IsRequested("TRUE")
            && !ProjectileInstanceArenaPlan.IsRequested(" true")
            && !ProjectileInstanceArenaPlan.IsRequested("true "), "plan-arena-default-off",
            "a non-admitted argument value switched the arena on");
        Check(ProjectileInstanceArenaPlan.IsRequested("true"), "plan-arena-exact-value",
            "the admitted argument value did not switch the arena on");

        // Wrong instance rejected: only the admitted id, compared ordinal, may use this arena.
        // The near-miss id below must be one that really is NOT admitted: `chancebulon-mouth` itself
        // has been admitted since #62, so the miss that is checked here is its `...2` neighbour.
        Check(ProjectileInstanceArenaPlan.MatchesInstance("bashellisk-side-wave"), "plan-instance-admitted",
            "the admitted instance id did not match");
        Check(!ProjectileInstanceArenaPlan.MatchesInstance(null)
            && !ProjectileInstanceArenaPlan.MatchesInstance("")
            && !ProjectileInstanceArenaPlan.MatchesInstance("Bashellisk-Side-Wave")
            && !ProjectileInstanceArenaPlan.MatchesInstance("enemy-ring")
            && !ProjectileInstanceArenaPlan.MatchesInstance("bashellisk-side-wave2")
            && !ProjectileInstanceArenaPlan.MatchesInstance("chancebulon-mouth2"), "plan-instance-rejected-when-wrong",
            "a foreign instance id was admitted by the arena plan");
        Check(ProjectileInstanceArenaPlan.Admitted("true", "bashellisk-side-wave")
            && !ProjectileInstanceArenaPlan.Admitted("true", "enemy-ring")
            && !ProjectileInstanceArenaPlan.Admitted("false", "bashellisk-side-wave")
            && !ProjectileInstanceArenaPlan.Admitted(null, "bashellisk-side-wave")
            && !ProjectileInstanceArenaPlan.Admitted("true", null), "plan-gate-combination",
            "the arena gate did not require the argument AND the admitted instance");

        // #205: the Mouser death-shard entry is admitted into the same deterministic empty room.
        Check(ProjectileInstanceArenaPlan.MatchesInstance("mouser-parts-death")
            && ProjectileInstanceArenaPlan.Admitted("true", "mouser-parts-death"),
            "plan-instance-mouser-admitted", "the #205 mouser-parts-death entry is not admitted by the arena plan");
        // Frozen identity: both peers derive it from the same text, and it must not drift silently.
        Check(ProjectileInstanceArenaPlan.GuidText() == "etgm-arena33-g138-77c98dcc6f820dcc",
            "plan-frozen-guid", "guid=" + ProjectileInstanceArenaPlan.GuidText());
        Check(ProjectileInstanceArenaPlan.RoomId() == 1900348985, "plan-frozen-room-id",
            "roomId=" + ProjectileInstanceArenaPlan.RoomId().ToString());
        // ---- geometry, asserted **per layout**. The default layout keeps exactly the frozen g138
        // numbers (and the top-level API - which reads the *selected* layout - is checked to return
        // them before any selection), and the long-lane layout gets its own independent oracle.
        Check(ProjectileInstanceArenaPlan.Current == ProjectileInstanceArenaPlan.Default
            && ProjectileInstanceArenaPlan.LayoutFor(null) == ProjectileInstanceArenaPlan.Default
            && ProjectileInstanceArenaPlan.LayoutFor("no-such-instance") == ProjectileInstanceArenaPlan.Default,
            "plan-default-layout-before-any-selection",
            "an unselected or unknown launch must keep the frozen default layout");

        ProjectileInstanceArenaPlan.Layout frozen = ProjectileInstanceArenaPlan.Default;
        Check(frozen.Key == "default" && frozen.Width == 40 && frozen.Height == 30,
            "plan-frozen-size", "size=" + frozen.Width + "x" + frozen.Height + " key=" + frozen.Key);

        int openCells = 0;
        for (int x = 0; x < frozen.Width; x++)
            for (int y = 0; y < frozen.Height; y++)
                if (frozen.CellIsFloor(x, y)) openCells++;
        Check(openCells == frozen.CellCount()
            && openCells == frozen.FloorCellCount()
            && openCells == ProjectileInstanceArenaPlan.FloorCellCount()
            && openCells == 1200, "plan-all-cells-open-floor",
            "open=" + openCells + " cells=" + frozen.CellCount()
                + " declared=" + frozen.FloorCellCount());

        int exitCells = 0;
        bool exitShapeOk = ProjectileInstanceArenaPlan.ExitCount == 1
            && ProjectileInstanceArenaPlan.ExitCellCount == 2
            && ProjectileInstanceArenaPlan.ExitCellY == 0;
        for (int x = 0; x < frozen.Width; x++)
            for (int y = 0; y < frozen.Height; y++)
                if (frozen.IsExitCell(x, y))
                {
                    exitCells++;
                    if (!frozen.CellIsFloor(x, y)) exitShapeOk = false;
                    if (y != 0 || (x != frozen.ExitCellX0 && x != frozen.ExitCellX1)) exitShapeOk = false;
                }
        Check(exitShapeOk && exitCells == ProjectileInstanceArenaPlan.ExitCellCount, "plan-exit-shape",
            "exitCells=" + exitCells + " declared=" + ProjectileInstanceArenaPlan.ExitCellCount
                + " y=" + ProjectileInstanceArenaPlan.ExitCellY);

        // The measured g117/g121 requirement was 11.9166565 units. The arena's centre lane is
        // recomputed here by an independent oracle (inset rectangle + room diagonal, exactly the
        // fixture's `InstanceBoundsClearance` geometry) instead of trusting the plan's own number.
        double clearanceOracle = DiagonalOracle(frozen.Width, frozen.Height);
        float clearance = frozen.CenterLaneClearance();
        Check(Math.Abs(clearanceOracle - clearance) < 0.001, "plan-clearance-matches-oracle",
            "plan=" + clearance.ToString("F6") + " oracle=" + clearanceOracle.ToString("F6"));
        Check(Math.Abs(clearanceOracle - 23.333333) < 0.002, "plan-frozen-clearance",
            "oracle=" + clearanceOracle.ToString("F6") + " expected 23.333333 for " + frozen.Width + "x" + frozen.Height
                + " inset " + ProjectileInstanceArenaPlan.WallInset);
        Check(clearance >= ProjectileInstanceArenaPlan.RequiredClearanceFloor && clearance >= 12f,
            "plan-clearance-floor", "clearance=" + clearance.ToString("F3"));
        Check(clearance - 11.9166565f >= 4f, "plan-clearance-outruns-measured-requirement",
            "clearance=" + clearance.ToString("F3") + " measured requirement=11.9166565");
        // The top-level API is the selected layout's, so the frozen number is what a launch that
        // selected nothing really publishes - not a second copy of the same constant.
        Check(ProjectileInstanceArenaPlan.CenterLaneClearance() == clearance
            && ProjectileInstanceArenaPlan.GuidText() == frozen.GuidText()
            && ProjectileInstanceArenaPlan.RoomId() == frozen.RoomId()
            && ProjectileInstanceArenaPlan.IdentityLine() == frozen.IdentityLine(),
            "plan-default-layout-is-what-an-unselected-launch-publishes",
            "plan=" + ProjectileInstanceArenaPlan.IdentityLine());

        string line = ProjectileInstanceArenaPlan.IdentityLine();
        Check(line.IndexOf("name=T00ARENA33") >= 0
            && line.IndexOf("guid=etgm-arena33-g138-77c98dcc6f820dcc") >= 0
            && line.IndexOf("roomId=1900348985") >= 0
            && line.IndexOf("size=40x30") >= 0
            && line.IndexOf("category=ENTRANCE") >= 0
            && line.IndexOf("exits=1x2") >= 0
            && line.IndexOf("cells=1200") >= 0
            && line.IndexOf("decorations=none") >= 0, "plan-identity-line", "line=" + line);
        Check(line.IndexOf("laneLong") < 0 && line.IndexOf("laneShort") < 0,
            "plan-identity-line-has-no-long-lane-fields", "line=" + line);

        // Two independent peer evaluations must agree on every identity component.
        string peerA = ProjectileInstanceArenaPlan.GuidText() + "|" + ProjectileInstanceArenaPlan.RoomId()
            + "|" + ProjectileInstanceArenaPlan.IdentityLine() + "|"
            + ProjectileInstanceArenaPlan.CenterLaneClearance().ToString("F6") + "|"
            + ProjectileInstanceArenaPlan.FloorCellCount();
        string peerB = ProjectileInstanceArenaPlan.GuidText() + "|" + ProjectileInstanceArenaPlan.RoomId()
            + "|" + ProjectileInstanceArenaPlan.IdentityLine() + "|"
            + ProjectileInstanceArenaPlan.CenterLaneClearance().ToString("F6") + "|"
            + ProjectileInstanceArenaPlan.FloorCellCount();
        Check(peerA == peerB && peerA.IndexOf("etgm-arena33-g138-77c98dcc6f820dcc") >= 0,
            "plan-peer-identity-equal", "A=" + peerA + " B=" + peerB);

        LongLaneContract(frozen);
    }

    // The long-lane layout (#42 tachyon / #43 grenade), asserted on its own numbers: it is a
    // genuinely bigger room, its exit stays inside its own border, its own clearance floor is
    // really provided in **both** direction along the long axis (a short return lane may not hide
    // behind a long outbound one), and its self-check really fails when that floor is not met.
    private static void LongLaneContract(ProjectileInstanceArenaPlan.Layout frozen)
    {
        ProjectileInstanceArenaPlan.Layout lane = ProjectileInstanceArenaPlan.LongLane;
        Check(lane != frozen && lane.Key == ProjectileInstanceArenaPlan.LongLaneKey
            && lane.RoomName == "T00ARENA80" && lane.Width == 80 && lane.Height == 40,
            "plan-long-lane-shape", "key=" + lane.Key + " name=" + lane.RoomName + " " + lane.Width + "x" + lane.Height);
        Check(lane.Width > lane.Height && lane.Width * lane.Height > frozen.Width * frozen.Height,
            "plan-long-lane-is-bigger", "long=" + lane.Width + "x" + lane.Height + " default=" + frozen.Width + "x" + frozen.Height);
        // A different room must be a different prototype on every peer, or the client would replay
        // the default room over the long one.
        Check(lane.GuidText() != frozen.GuidText() && lane.RoomId() != frozen.RoomId(),
            "plan-long-lane-identity-differs",
            "long=" + lane.GuidText() + "/" + lane.RoomId() + " default=" + frozen.GuidText() + "/" + frozen.RoomId());
        Check(lane.ExitCellX1 == lane.ExitCellX0 + 1 && lane.ExitCellX1 < lane.Width
            && lane.ExitCellX0 > 0, "plan-long-lane-exit-inside-its-own-border",
            "exitX0=" + lane.ExitCellX0 + " exitX1=" + lane.ExitCellX1 + " width=" + lane.Width);
        Check(lane.CellCount() == 3200 && lane.FloorCellCount() == lane.CellCount(),
            "plan-long-lane-all-cells-open-floor",
            "cells=" + lane.CellCount() + " floor=" + lane.FloorCellCount());

        // Independent oracle on the same inset rectangle the fixture scans: the long axis is x
        // (80 >= 40), so the outbound and return distances are the two x edges from the centre.
        double inset = ProjectileInstanceArenaPlan.WallInset;
        double oraclePositive = (lane.Width - inset) - 0.5 * lane.Width;
        double oracleNegative = 0.5 * lane.Width - inset;
        double oracleShort = (lane.Height - inset) - 0.5 * lane.Height;
        float positive = lane.LongAxisClearancePositive();
        float negative = lane.LongAxisClearanceNegative();
        float shortAxis = lane.ShortAxisClearance();
        Check(Math.Abs(oraclePositive - positive) < 0.001 && Math.Abs(oracleNegative - negative) < 0.001
            && Math.Abs(oracleShort - shortAxis) < 0.001, "plan-long-lane-clearance-matches-oracle",
            "plan=" + positive + "/" + negative + " short=" + shortAxis
                + " oracle=" + oraclePositive + "/" + oracleNegative + " short=" + oracleShort);
        Check(Math.Abs(positive - 39) < 0.002 && Math.Abs(negative - 39) < 0.002,
            "plan-long-lane-frozen-clearance",
            "positive=" + positive.ToString("F6") + " negative=" + negative.ToString("F6")
                + " expected 39/39 for " + lane.Width + "x" + lane.Height + " inset " + inset);
        // Both directions, not just the outbound one: the return lane is reported, never hidden.
        Check(positive >= lane.ClearanceFloor && negative >= lane.ClearanceFloor,
            "plan-long-lane-both-directions-clear-its-floor",
            "positive=" + positive.ToString("F3") + " negative=" + negative.ToString("F3")
                + " floor=" + lane.ClearanceFloor.ToString("F3"));
        // The entries this layout exists for: #42's measured endpoint distance and #43's measured
        // plane reach. Neither driver's own requirement moves; the room has to be big enough.
        Check(positive >= 32f && positive >= 28.8328152f, "plan-long-lane-covers-tachyon-and-grenade",
            "longAxis=" + positive.ToString("F3") + " tachyon=32 grenade=28.8328152");
        string laneFailure;
        Check(lane.Validate(out laneFailure), "plan-long-lane-self-check",
            "the long-lane layout must validate: " + (laneFailure == null ? "<none>" : laneFailure));

        // The self-check is a real runtime check, not a folded-away branch: a layout whose own lane
        // is below the floor it exists to provide must be refused.
        string shortFailure;
        ProjectileInstanceArenaPlan.Layout tooShort = new ProjectileInstanceArenaPlan.Layout(
            "synthetic-too-short-lane", "T00ARENA80SHORT", 80, 40, 39, 40, 39.5f, true, "etgm-synthetic-", "etgm-synthetic");
        Check(!tooShort.Validate(out shortFailure) && shortFailure != null
            && shortFailure.IndexOf("long-lane clearance") >= 0, "plan-long-lane-self-check-refuses-short-lane",
            "a long lane below its own floor must fail: failure=" + (shortFailure == null ? "<none>" : shortFailure));
        string exitFailure;
        ProjectileInstanceArenaPlan.Layout badExit = new ProjectileInstanceArenaPlan.Layout(
            "synthetic-bad-exit", "T00ARENA80BAD", 80, 40, 79, 80, 32f, true, "etgm-synthetic-", "etgm-synthetic");
        Check(!badExit.Validate(out exitFailure) && exitFailure != null
            && exitFailure.IndexOf("exit cells") >= 0, "plan-long-lane-self-check-refuses-out-of-border-exit",
            "an exit outside the room must fail: failure=" + (exitFailure == null ? "<none>" : exitFailure));

        // The selection is a pure function of the instance id, so both peers derive the same room.
        ProjectileInstanceArenaPlan.Layout first = ProjectileInstanceArenaPlan.LayoutFor("boom");
        ProjectileInstanceArenaPlan.SelectFor("no-such-instance");
        ProjectileInstanceArenaPlan.Layout second = ProjectileInstanceArenaPlan.LayoutFor("boom");
        Check(first != null && ReferenceEquals(first, second)
            && ProjectileInstanceArenaPlan.Current == ProjectileInstanceArenaPlan.Default,
            "plan-layout-selection-is-pure",
            "a foreign id must not disturb the decision, and an unknown id keeps the default");
        ProjectileInstanceArenaPlan.Layout selected = ProjectileInstanceArenaPlan.SelectFor("bashellisk-side-wave");
        Check(ReferenceEquals(selected, frozen) && ProjectileInstanceArenaPlan.Current == frozen
            && ProjectileInstanceArenaPlan.GuidText() == "etgm-arena33-g138-77c98dcc6f820dcc",
            "plan-layout-selection-keeps-the-frozen-identity",
            "an admitted default entry must still publish the g138 guid, got " + ProjectileInstanceArenaPlan.GuidText());
        // Wiring an entry onto a layout is a separate, explicit step. What this protects is that no
        // admitted id silently inherits a non-default layout, and that an entry that WAS wired sits
        // on exactly the layout it was wired to. It carries the frozen list of the only ids allowed
        // off the default layout, so it still fails the moment a new id starts inheriting one.
        var expectedNonDefault = new Dictionary<string, ProjectileInstanceArenaPlan.Layout> {
            { "grenade-height-bounce", ProjectileInstanceArenaPlan.LongLane },
            { "tachyon-endpoint-reverse", ProjectileInstanceArenaPlan.LongLane },
            { "black-hole-base-field", ProjectileInstanceArenaPlan.LongLane },
            // #46: the measured beam reach is 22.25 units, the fixture's own lane gate asks for
            // `reach + 2` = 24.25, and the default 40x30 room's own centre lane is 23.333 -- the
            // entry was structurally unable to pass there, so it is wired to the long room.
            { "raiden-multitarget-beam", ProjectileInstanceArenaPlan.LongLane },
            { "dragun-negative-wiggle", ProjectileInstanceArenaPlan.TallLane },
            { "dragun-negative-space-pattern", ProjectileInstanceArenaPlan.TallLane },
        };
        // Read the real admission table (the layout decision itself) rather than a restated list, so
        // an id added to it is judged here without anyone remembering to update this check.
        FieldInfo tableField = typeof(ProjectileInstanceArenaPlan).GetField("Admissions",
            BindingFlags.NonPublic | BindingFlags.Static);
        Array table = tableField == null ? null : tableField.GetValue(null) as Array;
        List<string> offDefault = new List<string>();
        List<string> misrouted = new List<string>();
        if (table == null)
        {
            misrouted.Add("admissions table unreadable");
        }
        else
        {
            for (int i = 0; i < table.Length; i++)
            {
                object row = table.GetValue(i);
                string id = (string)row.GetType().GetField("Id", BindingFlags.Public | BindingFlags.Instance).GetValue(row);
                ProjectileInstanceArenaPlan.Layout wired = (ProjectileInstanceArenaPlan.Layout)
                    row.GetType().GetField("Layout", BindingFlags.Public | BindingFlags.Instance).GetValue(row);
                ProjectileInstanceArenaPlan.Layout declared = expectedNonDefault.ContainsKey(id)
                    ? expectedNonDefault[id] : ProjectileInstanceArenaPlan.Default;
                if (wired != declared) misrouted.Add(id);
                if (wired != ProjectileInstanceArenaPlan.Default) offDefault.Add(id);
                if (ProjectileInstanceArenaPlan.LayoutFor(id) != wired) misrouted.Add(id + ":LayoutFor");
            }
        }
        // Every frozen non-default wiring must really be present in the table, and nothing else may
        // be off the default layout.
        foreach (KeyValuePair<string, ProjectileInstanceArenaPlan.Layout> entry in expectedNonDefault)
            if (!offDefault.Contains(entry.Key)) misrouted.Add(entry.Key + ":not-wired");
        Check(misrouted.Count == 0 && offDefault.Count == expectedNonDefault.Count,
            "plan-only-wired-entries-use-a-non-default-layout",
            "offDefault=[" + string.Join(",", offDefault.ToArray()) + "] expected=["
                + string.Join(",", new List<string>(expectedNonDefault.Keys).ToArray()) + "] misrouted=["
                + string.Join(",", misrouted.ToArray()) + "]");
        // ---- the runtime entry reads *this* table. `SelectFor` is the only place the arena runtime
        // decides a layout, so for every admitted id it must hand back exactly the admission row's
        // layout, and every top-level accessor the prototype, the published identity and the
        // self-check really read must report that same object. A round that edits the table but
        // leaves the runtime on the old room fails here instead of in a two-peer native run:
        // build/native46-motion-20261018-101430Z shows a run where the table moved but the driver
        // kept measuring in the old lane, and only the native log could tell.
        List<string> unselected = new List<string>();
        if (table == null) unselected.Add("admissions table unreadable");
        else
        {
            for (int i = 0; i < table.Length; i++)
            {
                object row = table.GetValue(i);
                string id = (string)row.GetType().GetField("Id", BindingFlags.Public | BindingFlags.Instance).GetValue(row);
                ProjectileInstanceArenaPlan.Layout wired = (ProjectileInstanceArenaPlan.Layout)
                    row.GetType().GetField("Layout", BindingFlags.Public | BindingFlags.Instance).GetValue(row);
                ProjectileInstanceArenaPlan.Layout entered = ProjectileInstanceArenaPlan.SelectFor(id);
                if (!ReferenceEquals(entered, wired)
                    || !ReferenceEquals(ProjectileInstanceArenaPlan.Current, wired)
                    || ProjectileInstanceArenaPlan.CurrentRoomName() != wired.RoomName
                    || ProjectileInstanceArenaPlan.CurrentWidth() != wired.Width
                    || ProjectileInstanceArenaPlan.CurrentHeight() != wired.Height
                    || ProjectileInstanceArenaPlan.CurrentExitCellX0() != wired.ExitCellX0
                    || ProjectileInstanceArenaPlan.CurrentExitCellX1() != wired.ExitCellX1
                    || ProjectileInstanceArenaPlan.GuidText() != wired.GuidText()
                    || ProjectileInstanceArenaPlan.RoomId() != wired.RoomId()
                    || ProjectileInstanceArenaPlan.IdentityLine() != wired.IdentityLine())
                    unselected.Add(id);
            }
        }
        Check(table != null && unselected.Count == 0, "plan-runtime-entry-selects-the-admission-layout",
            "unselected=[" + string.Join(",", unselected.ToArray()) + "]");
        // #46 as it really ran: the entry's runtime room is the 80x40 long room, the same box the
        // native install published (build/native46-motion-20261018-101430Z native/A/realplay.log:1),
        // not the default 40x30 one the round was assumed to be stuck on.
        ProjectileInstanceArenaPlan.Layout raidenRoom = ProjectileInstanceArenaPlan.SelectFor("raiden-multitarget-beam");
        Check(ReferenceEquals(raidenRoom, ProjectileInstanceArenaPlan.LongLane)
            && ProjectileInstanceArenaPlan.CurrentWidth() == 80 && ProjectileInstanceArenaPlan.CurrentHeight() == 40
            && ProjectileInstanceArenaPlan.CurrentRoomName() == "T00ARENA80"
            && ProjectileInstanceArenaPlan.IdentityLine().IndexOf("size=80x40", StringComparison.Ordinal) >= 0,
            "plan-raiden-enters-the-long-room",
            "the #46 entry must enter the 80x40 room: " + ProjectileInstanceArenaPlan.IdentityLine());
        // The beam's own requirement, executed through the function the driver now calls and against
        // the run's measured numbers: 21.5333233 units of chain -> 90 bones -> 22.25 reach -> 24.25.
        Check(ProjectileInstanceArenaPlan.BeamLaneRequirement(22.25f) == 24.25f
            && ProjectileInstanceArenaPlan.BeamLaneRequirement(0f) == 2f
            && ProjectileInstanceArenaPlan.BeamLaneRequirement(28.8328152f) > 28.8328152f,
            "plan-beam-lane-requirement-is-the-measured-reach-plus-margin",
            "requirement=" + ProjectileInstanceArenaPlan.BeamLaneRequirement(22.25f).ToString("F3"));
        Check(ProjectileInstanceArenaPlan.LaneHolds(24.25f, 24.25f, 24.25f)
            && !ProjectileInstanceArenaPlan.LaneHolds(20.027757f, 19.5f, 24.25f)
            && !ProjectileInstanceArenaPlan.LaneHolds(40f, 12f, 24.25f),
            "plan-beam-lane-holds-both-directions",
            "a lane short in either direction must not hold the beam");
        // The room the entry is wired to must really provide it, through the same number the driver
        // selects its lane with (`Layout.ClearanceFloor`) and through the geometry the fixture scans.
        // Moving #46 onto a room too small for its own beam fails offline here instead of in the
        // native run, which is what the placeholder floor let through last round.
        ProjectileInstanceArenaPlan.Layout wiredRaidenRoom = ProjectileInstanceArenaPlan.LayoutFor("raiden-multitarget-beam");
        float raidenNeeded = ProjectileInstanceArenaPlan.BeamLaneRequirement(22.25f);
        Check(wiredRaidenRoom.ClearanceFloor >= raidenNeeded
            && wiredRaidenRoom.LongAxisClearancePositive() >= raidenNeeded
            && wiredRaidenRoom.LongAxisClearanceNegative() >= raidenNeeded,
            "plan-long-lane-covers-the-raiden-beam",
            "floor=" + wiredRaidenRoom.ClearanceFloor.ToString("F3") + " lane="
                + wiredRaidenRoom.LongAxisClearancePositive().ToString("F3") + "/"
                + wiredRaidenRoom.LongAxisClearanceNegative().ToString("F3")
                + " required=" + raidenNeeded.ToString("F3"));
        // The default id sets the frozen identity and an unadmitted id still falls through to it.
        Check(ProjectileInstanceArenaPlan.LayoutFor("bashellisk-side-wave") == ProjectileInstanceArenaPlan.Default
            && ProjectileInstanceArenaPlan.LayoutFor("trail-zone-delayed-hit") == ProjectileInstanceArenaPlan.Default
            && ProjectileInstanceArenaPlan.LayoutFor("bossintro-blobulord") == ProjectileInstanceArenaPlan.Default
            && !ProjectileInstanceArenaPlan.MatchesInstance("boom")
            && ProjectileInstanceArenaPlan.LayoutFor("boom") == ProjectileInstanceArenaPlan.Default,
            "plan-unwired-entries-still-default",
            "an unwired or unadmitted id must keep resolving to the frozen default layout");
        ProjectileInstanceArenaPlan.SelectFor(null);
        Check(ProjectileInstanceArenaPlan.Current == ProjectileInstanceArenaPlan.Default,
            "plan-layout-selection-resets-to-default",
            "a launch that named no instance must fall back to the frozen default layout");
    }

    // The fixture's own `InstanceBoundsClearance` geometry, restated independently: the inset
    // rectangle's four edges and the room diagonal from the centre, clamped to the scan limit.
    private static double DiagonalOracle(int width, int height)
    {
        double inset = ProjectileInstanceArenaPlan.WallInset;
        double roomWidth = width, roomHeight = height;
        double length = Math.Sqrt(roomWidth * roomWidth + roomHeight * roomHeight);
        double ax = roomWidth / length, ay = roomHeight / length;
        double centerX = 0.5 * roomWidth, centerY = 0.5 * roomHeight;
        double xMin = inset, xMax = roomWidth - inset, yMin = inset, yMax = roomHeight - inset;
        double oracle = double.MaxValue;
        if (ax > 0.000001) oracle = Math.Min(oracle, (xMax - centerX) / ax);
        if (ax < -0.000001) oracle = Math.Min(oracle, (xMin - centerX) / ax);
        if (ay > 0.000001) oracle = Math.Min(oracle, (yMax - centerY) / ay);
        if (ay < -0.000001) oracle = Math.Min(oracle, (yMin - centerY) / ay);
        return Math.Min(oracle, ProjectileInstanceArenaPlan.MaximumScanDistance);
    }

    // ---------------------------------------------------------------------------------------------
    // g143/g146: the native-cleanup capture contract, executed as real code. The arena source is
    // compiled plan-only into this executable, so these calls are the very state machine the probe
    // ships; only the identity carriers are synthetic objects instead of live Unity ones.
    private sealed class Floor
    {
        public object Dungeon = new object();
        public object Data = new object();
        public string FloorName = "base_castle_01";
        public object Prototype = new object();
        public object Impostor = new object();
        public object[] Rooms;
        public object[] Areas;
        public object[] Prototypes;
        public object Entrance;
        public int ArenaRoom;

        public static Floor Build(int arenaRoom, int roomCount, int prototypeCount)
        {
            Floor floor = new Floor();
            floor.ArenaRoom = arenaRoom;
            floor.Rooms = new object[roomCount];
            floor.Areas = new object[roomCount];
            for (int i = 0; i < roomCount; i++) { floor.Rooms[i] = new object(); floor.Areas[i] = new object(); }
            floor.Prototypes = new object[prototypeCount];
            for (int i = 0; i < prototypeCount; i++) floor.Prototypes[i] = new object();
            // First-seen order: the arena prototype is the first prototype the room list mentions.
            floor.Prototypes[0] = floor.Prototype;
            floor.Entrance = floor.Rooms[arenaRoom];
            return floor;
        }

        // What the room list looks like at the capture: every room still carries a prototype.
        public object[] LivePrototypes()
        {
            object[] live = new object[Rooms.Length];
            for (int i = 0; i < live.Length; i++) live[i] = Prototypes[i % Prototypes.Length];
            live[ArenaRoom] = Prototype;
            return live;
        }

        // What the native cleanup leaves behind: `area.prototypeRoom` null on every room.
        public object[] CleanedPrototypes()
        {
            return new object[Rooms.Length];
        }

        public ProjectileInstanceArenaObservation Snapshot(int room, object[] livePrototypes)
        {
            ProjectileInstanceArenaObservation observation = new ProjectileInstanceArenaObservation();
            observation.Dungeon = Dungeon;
            observation.Data = Data;
            observation.FloorName = FloorName;
            observation.Prototype = Prototype;
            observation.PrototypeName = ProjectileInstanceArenaPlan.CurrentRoomName();
            observation.PrototypeGuid = ProjectileInstanceArenaPlan.GuidText();
            observation.PrototypeRoomId = ProjectileInstanceArenaPlan.RoomId();
            observation.PrototypeWidth = ProjectileInstanceArenaPlan.CurrentWidth();
            observation.PrototypeHeight = ProjectileInstanceArenaPlan.CurrentHeight();
            observation.PrototypeCategory = ProjectileInstanceArenaCleanupContract.EntranceCategory;
            observation.Rooms = Rooms;
            observation.RoomPrototypes = livePrototypes;
            observation.Prototypes = Prototypes;
            observation.Room = Rooms[room];
            observation.RoomIndex = room;
            observation.Area = Areas[room];
            observation.AreaLivePrototype = livePrototypes[room];
            observation.AreaName = ProjectileInstanceArenaPlan.CurrentRoomName();
            observation.AreaWidth = ProjectileInstanceArenaPlan.CurrentWidth();
            observation.AreaHeight = ProjectileInstanceArenaPlan.CurrentHeight();
            observation.AreaCategory = ProjectileInstanceArenaCleanupContract.EntranceCategory;
            observation.Entrance = Entrance;
            observation.PrototypeIndex = IndexIn(Prototypes, Prototype);
            return observation;
        }
    }

    private static int IndexIn(object[] items, object item)
    {
        if (items == null) return -1;
        for (int i = 0; i < items.Length; i++)
            if (object.ReferenceEquals(items[i], item)) return i;
        return -1;
    }

    // Runs the shipped gate against `live` while `captured` is what the native cleanup observed.
    // Reset+Observe here is exactly the fixture's own sequence (clear on Request/flow rebuild, then
    // the native cleanup captures), so a refusal cannot come from leftover state.
    private static bool Measure(ProjectileInstanceArenaObservation captured,
        ProjectileInstanceArenaObservation live, object fixturePrototype, out string failure)
    {
        int roomIndex, prototypeIndex;
        return Measure(captured, live, fixturePrototype, out failure, out roomIndex, out prototypeIndex);
    }

    private static bool Measure(ProjectileInstanceArenaObservation captured,
        ProjectileInstanceArenaObservation live, object fixturePrototype, out string failure,
        out int roomIndex, out int prototypeIndex)
    {
        ProjectileInstanceArenaCleanupContract.Reset();
        if (captured != null) ProjectileInstanceArenaCleanupContract.Observe(captured);
        return ProjectileInstanceArenaCleanupContract.Evaluate(live, fixturePrototype, out failure,
            out roomIndex, out prototypeIndex);
    }

    private static void CleanupContract()
    {
        string failure;
        int roomIndex, prototypeIndex;

        // ---- the g143 regression as a property: a live room whose prototype the native cleanup
        // already nulled can never pass on its own, however well it looks.
        Floor floor = Floor.Build(2, 5, 4);
        ProjectileInstanceArenaCleanupContract.Reset();
        bool ok = ProjectileInstanceArenaCleanupContract.Evaluate(floor.Snapshot(2, floor.CleanedPrototypes()),
            floor.Prototype, out failure, out roomIndex, out prototypeIndex);
        Check(!ok && failure != null && failure.IndexOf("no-cleanup-capture") >= 0,
            "cleanup-uncaptured-room-refused",
            "a live room with no cleanup capture must be refused: ok=" + ok + " failure=" + (failure == null ? "<none>" : failure));

        // ---- positive control: exactly the real sequence, capture first and then the same floor
        // measured with the prototypes natively unloaded.
        ProjectileInstanceArenaCleanupContract.Reset();
        ProjectileInstanceArenaCleanupContract.Observe(floor.Snapshot(2, floor.LivePrototypes()));
        Check(ProjectileInstanceArenaCleanupContract.State == ProjectileInstanceArenaCleanupContract.Active
            && ProjectileInstanceArenaCleanupContract.Capture != null
            && ProjectileInstanceArenaCleanupContract.Captures == 1,
            "cleanup-capture-active", "the cleanup observation must become the active capture: "
                + ProjectileInstanceArenaCleanupContract.Describe());
        ok = ProjectileInstanceArenaCleanupContract.Evaluate(floor.Snapshot(2, floor.CleanedPrototypes()),
            floor.Prototype, out failure, out roomIndex, out prototypeIndex);
        Check(ok && roomIndex == 2 && prototypeIndex == 0, "cleanup-normal-unload-passes",
            "the captured room must pass once the native cleanup unloaded its prototype: ok=" + ok
                + " roomIndex=" + roomIndex + " prototypeIndex=" + prototypeIndex
                + " failure=" + (failure == null ? "<none>" : failure));
        ok = ProjectileInstanceArenaCleanupContract.Evaluate(floor.Snapshot(2, floor.LivePrototypes()),
            floor.Prototype, out failure, out roomIndex, out prototypeIndex);
        Check(ok, "cleanup-live-prototype-still-bound-passes",
            "a floor whose prototype was not unloaded yet is the same room: ok=" + ok
                + " failure=" + (failure == null ? "<none>" : failure));

        // ---- wrong prototype object, including a same-shaped impostor
        ProjectileInstanceArenaObservation live = floor.Snapshot(2, floor.CleanedPrototypes());
        ProjectileInstanceArenaObservation impostor = floor.Snapshot(2, floor.CleanedPrototypes());
        impostor.Prototype = floor.Impostor;
        ProjectileInstanceArenaObservation swappedAreaPrototype = floor.Snapshot(2, floor.CleanedPrototypes());
        swappedAreaPrototype.AreaLivePrototype = floor.Impostor;
        object[] replaced = floor.CleanedPrototypes();
        replaced[0] = floor.Impostor;
        ProjectileInstanceArenaObservation replacedOther = floor.Snapshot(2, replaced);
        Check(!Measure(floor.Snapshot(2, floor.LivePrototypes()), live, floor.Impostor, out failure)
            && failure.IndexOf("different prototype object") >= 0, "cleanup-impostor-prototype-refused",
            "a same-name/same-guid prototype object must not be admitted: " + (failure == null ? "<none>" : failure));
        Check(!Measure(impostor, live, floor.Prototype, out failure)
            && failure.IndexOf("different prototype object") >= 0, "cleanup-captured-impostor-refused",
            "a capture that observed another prototype object must be refused: " + (failure == null ? "<none>" : failure));
        Check(!Measure(floor.Snapshot(2, floor.LivePrototypes()), swappedAreaPrototype, floor.Prototype, out failure)
            && failure.IndexOf("prototype the native cleanup did not capture") >= 0,
            "cleanup-swapped-area-prototype-refused",
            "a measured area carrying a foreign prototype must be refused: " + (failure == null ? "<none>" : failure));
        Check(!Measure(floor.Snapshot(2, floor.LivePrototypes()), replacedOther, floor.Prototype, out failure)
            && failure.IndexOf("now carries a different prototype") >= 0,
            "cleanup-room-prototype-replaced-refused",
            "a room that silently received another prototype must be refused: " + (failure == null ? "<none>" : failure));
        ProjectileInstanceArenaObservation captureWithoutAreaPrototype = floor.Snapshot(2, floor.LivePrototypes());
        captureWithoutAreaPrototype.AreaLivePrototype = null;
        Check(!Measure(captureWithoutAreaPrototype, live, floor.Prototype, out failure)
            && failure.IndexOf("did not see the fixture prototype on the area") >= 0,
            "cleanup-capture-must-see-area-prototype", "a capture that never saw the prototype on the area proves nothing: "
                + (failure == null ? "<none>" : failure));

        // ---- swapped identity carriers and a regenerated floor
        ProjectileInstanceArenaObservation otherRoom = floor.Snapshot(3, floor.CleanedPrototypes());
        ProjectileInstanceArenaObservation otherArea = floor.Snapshot(2, floor.CleanedPrototypes());
        otherArea.Area = floor.Areas[3];
        ProjectileInstanceArenaObservation otherData = floor.Snapshot(2, floor.CleanedPrototypes());
        otherData.Data = new object();
        ProjectileInstanceArenaObservation otherDungeon = floor.Snapshot(2, floor.CleanedPrototypes());
        otherDungeon.Dungeon = new object();
        ProjectileInstanceArenaObservation otherFloor = floor.Snapshot(2, floor.CleanedPrototypes());
        otherFloor.FloorName = "base_gungeon_01";
        ProjectileInstanceArenaObservation regenerated = floor.Snapshot(2, floor.CleanedPrototypes());
        regenerated.Rooms = new object[] { floor.Rooms[0], floor.Rooms[1], floor.Rooms[2], floor.Rooms[3], floor.Rooms[4], new object() };
        ProjectileInstanceArenaObservation rebuiltRoom = floor.Snapshot(2, floor.CleanedPrototypes());
        rebuiltRoom.Rooms = new object[] { floor.Rooms[0], floor.Rooms[1], new object(), floor.Rooms[3], floor.Rooms[4] };
        ProjectileInstanceArenaObservation notEntrance = floor.Snapshot(2, floor.CleanedPrototypes());
        notEntrance.Entrance = floor.Rooms[1];
        Check(!Measure(floor.Snapshot(2, floor.LivePrototypes()), otherRoom, floor.Prototype, out failure)
            && failure.IndexOf("measured room is not the room") >= 0, "cleanup-swapped-room-refused",
            "another room must not satisfy the capture: " + (failure == null ? "<none>" : failure));
        Check(!Measure(floor.Snapshot(2, floor.LivePrototypes()), otherArea, floor.Prototype, out failure)
            && failure.IndexOf("cell area is not the area") >= 0, "cleanup-swapped-area-refused",
            "the same room with another cell area must be refused: " + (failure == null ? "<none>" : failure));
        Check(!Measure(floor.Snapshot(2, floor.LivePrototypes()), otherData, floor.Prototype, out failure)
            && failure.IndexOf("dungeon data changed") >= 0, "cleanup-swapped-data-refused",
            "another DungeonData must be refused: " + (failure == null ? "<none>" : failure));
        Check(!Measure(floor.Snapshot(2, floor.LivePrototypes()), otherDungeon, floor.Prototype, out failure)
            && failure.IndexOf("dungeon instance changed") >= 0, "cleanup-swapped-dungeon-refused",
            "another Dungeon instance must be refused: " + (failure == null ? "<none>" : failure));
        Check(!Measure(floor.Snapshot(2, floor.LivePrototypes()), otherFloor, floor.Prototype, out failure)
            && failure.IndexOf("floor prefab changed") >= 0, "cleanup-other-floor-refused",
            "another floor prefab must be refused: " + (failure == null ? "<none>" : failure));
        Check(!Measure(floor.Snapshot(2, floor.LivePrototypes()), regenerated, floor.Prototype, out failure)
            && failure.IndexOf("room list changed") >= 0, "cleanup-room-list-changed-refused",
            "a regenerated room list must be refused: " + (failure == null ? "<none>" : failure));
        Check(!Measure(floor.Snapshot(2, floor.LivePrototypes()), rebuiltRoom, floor.Prototype, out failure)
            && failure.IndexOf("is not the room the native cleanup captured") >= 0,
            "cleanup-room-replaced-refused",
            "a room object replaced in place must be refused: " + (failure == null ? "<none>" : failure));
        Check(!Measure(floor.Snapshot(2, floor.LivePrototypes()), notEntrance, floor.Prototype, out failure)
            && failure.IndexOf("no longer the generated entrance") >= 0, "cleanup-entrance-lost-refused",
            "a room that stopped being the generated entrance must be refused: " + (failure == null ? "<none>" : failure));

        // ---- wrong indices and drifted identity
        ProjectileInstanceArenaObservation wrongRoomIndex = floor.Snapshot(2, floor.LivePrototypes());
        wrongRoomIndex.RoomIndex = 1;
        ProjectileInstanceArenaObservation wrongPrototypeIndex = floor.Snapshot(2, floor.LivePrototypes());
        wrongPrototypeIndex.PrototypeIndex = 3;
        ProjectileInstanceArenaObservation missingPrototypeIndex = floor.Snapshot(2, floor.LivePrototypes());
        missingPrototypeIndex.PrototypeIndex = -1;
        ProjectileInstanceArenaObservation driftedName = floor.Snapshot(2, floor.LivePrototypes());
        driftedName.AreaName = ProjectileInstanceArenaPlan.RoomName + "X";
        ProjectileInstanceArenaObservation driftedSize = floor.Snapshot(2, floor.LivePrototypes());
        driftedSize.AreaHeight = ProjectileInstanceArenaPlan.RoomHeight + 1;
        ProjectileInstanceArenaObservation driftedCategory = floor.Snapshot(2, floor.LivePrototypes());
        driftedCategory.AreaCategory = 2;
        ProjectileInstanceArenaObservation driftedPrototype = floor.Snapshot(2, floor.LivePrototypes());
        driftedPrototype.PrototypeGuid = "etgm-renamed";
        Check(!Measure(wrongRoomIndex, live, floor.Prototype, out failure)
            && failure.IndexOf("room index is inconsistent") >= 0, "cleanup-wrong-room-index-refused",
            "a capture whose room index does not point at its room must be refused: " + (failure == null ? "<none>" : failure));
        Check(!Measure(wrongPrototypeIndex, live, floor.Prototype, out failure)
            && failure.IndexOf("first-seen prototype index is inconsistent") >= 0, "cleanup-wrong-prototype-index-refused",
            "a capture whose prototype index does not point at the fixture prototype must be refused: "
                + (failure == null ? "<none>" : failure));
        Check(!Measure(missingPrototypeIndex, live, floor.Prototype, out failure)
            && failure.IndexOf("first-seen prototype index is inconsistent") >= 0, "cleanup-missing-prototype-index-refused",
            "a capture without a layout prototype index must be refused: " + (failure == null ? "<none>" : failure));
        Check(!Measure(floor.Snapshot(2, floor.LivePrototypes()), driftedName, floor.Prototype, out failure)
            && failure.IndexOf("live area name") >= 0, "cleanup-drifted-area-name-refused",
            "a renamed area must be refused: " + (failure == null ? "<none>" : failure));
        Check(!Measure(floor.Snapshot(2, floor.LivePrototypes()), driftedSize, floor.Prototype, out failure)
            && failure.IndexOf("live area size") >= 0, "cleanup-drifted-area-size-refused",
            "a resized area must be refused: " + (failure == null ? "<none>" : failure));
        Check(!Measure(floor.Snapshot(2, floor.LivePrototypes()), driftedCategory, floor.Prototype, out failure)
            && failure.IndexOf("live area category") >= 0, "cleanup-drifted-area-category-refused",
            "an area that left the entrance category must be refused: " + (failure == null ? "<none>" : failure));
        Check(!Measure(driftedPrototype, live, floor.Prototype, out failure)
            && failure.IndexOf("captured prototype guid") >= 0, "cleanup-drifted-prototype-refused",
            "a capture whose own identity drifted must be refused: " + (failure == null ? "<none>" : failure));

        // ---- re-entrancy, regeneration and the failure/ignore/reset lifecycle
        ProjectileInstanceArenaCleanupContract.Reset();
        ProjectileInstanceArenaCleanupContract.Observe(floor.Snapshot(2, floor.LivePrototypes()));
        ProjectileInstanceArenaCleanupContract.Observe(floor.Snapshot(2, floor.LivePrototypes()));
        Check(ProjectileInstanceArenaCleanupContract.State != null
            && ProjectileInstanceArenaCleanupContract.State.StartsWith("invalid:repeated-cleanup", StringComparison.Ordinal)
            && ProjectileInstanceArenaCleanupContract.Capture == null
            && ProjectileInstanceArenaCleanupContract.Superseded == 1,
            "cleanup-repeated-cleanup-invalidated", "a second native cleanup must invalidate the identity: "
                + ProjectileInstanceArenaCleanupContract.Describe());
        Check(!ProjectileInstanceArenaCleanupContract.Evaluate(live, floor.Prototype, out failure,
            out roomIndex, out prototypeIndex) && failure.IndexOf("repeated-cleanup") >= 0,
            "cleanup-reentrant-measurement-refused",
            "a re-entrant cleanup must not leave a passing capture: " + (failure == null ? "<none>" : failure));
        ProjectileInstanceArenaCleanupContract.Reset();
        ProjectileInstanceArenaCleanupContract.Observe(floor.Snapshot(2, floor.LivePrototypes()));
        ProjectileInstanceArenaCleanupContract.Fail("cleanup-capture-exception:NullReferenceException");
        Check(!ProjectileInstanceArenaCleanupContract.Evaluate(live, floor.Prototype, out failure,
            out roomIndex, out prototypeIndex) && failure.IndexOf("cleanup-capture-exception") >= 0,
            "cleanup-capture-failure-invalidated",
            "a capture exception must invalidate instead of keeping the previous state: "
                + (failure == null ? "<none>" : failure));
        ProjectileInstanceArenaCleanupContract.Reset();
        ProjectileInstanceArenaCleanupContract.IgnoreCleanup(new object(), new object());
        ProjectileInstanceArenaCleanupContract.IgnoreCleanup(new object(), new object());
        Check(ProjectileInstanceArenaCleanupContract.State == ProjectileInstanceArenaCleanupContract.NoCapture
            && ProjectileInstanceArenaCleanupContract.Ignored == 2
            && !ProjectileInstanceArenaCleanupContract.Evaluate(live, floor.Prototype, out failure,
                out roomIndex, out prototypeIndex), "cleanup-foreign-floor-ignored",
            "a cleanup on a floor without the arena must not create a capture: "
                + ProjectileInstanceArenaCleanupContract.Describe());
        ProjectileInstanceArenaCleanupContract.Reset();
        ProjectileInstanceArenaCleanupContract.Observe(floor.Snapshot(2, floor.LivePrototypes()));
        ProjectileInstanceArenaCleanupContract.IgnoreCleanup(new object(), new object());
        Check(ProjectileInstanceArenaCleanupContract.Evaluate(live, floor.Prototype, out failure,
            out roomIndex, out prototypeIndex) && ProjectileInstanceArenaCleanupContract.Ignored == 1,
            "cleanup-unrelated-empty-keeps-capture", "an unrelated empty floor must not invalidate the measured floor");
        object[][] emptyOwners = {
            new object[] { floor.Dungeon, floor.Data },
            new object[] { floor.Dungeon, new object() },
            new object[] { new object(), floor.Data },
            new object[] { floor.Dungeon, null }
        };
        string[] emptyNames = {
            "cleanup-empty-repeat-invalidated", "cleanup-empty-replaced-data-invalidated",
            "cleanup-empty-reused-data-invalidated", "cleanup-empty-missing-data-invalidated"
        };
        for (int i = 0; i < emptyOwners.Length; i++)
        {
            ProjectileInstanceArenaCleanupContract.Reset();
            ProjectileInstanceArenaCleanupContract.Observe(floor.Snapshot(2, floor.LivePrototypes()));
            ProjectileInstanceArenaCleanupContract.IgnoreCleanup(emptyOwners[i][0], emptyOwners[i][1]);
            Check(!ProjectileInstanceArenaCleanupContract.Evaluate(live, floor.Prototype, out failure,
                out roomIndex, out prototypeIndex)
                && ProjectileInstanceArenaCleanupContract.Capture == null
                && ProjectileInstanceArenaCleanupContract.Superseded == 1
                && failure.IndexOf("repeated-cleanup-without-prototype", StringComparison.Ordinal) >= 0,
                emptyNames[i], "an empty cleanup sharing the captured dungeon or data must retire its identity");
        }
        ProjectileInstanceArenaCleanupContract.Reset();
        ProjectileInstanceArenaCleanupContract.Observe(floor.Snapshot(2, floor.LivePrototypes()));
        ProjectileInstanceArenaCleanupContract.Reset();
        Check(!ProjectileInstanceArenaCleanupContract.Evaluate(live, floor.Prototype, out failure,
            out roomIndex, out prototypeIndex) && failure.IndexOf("no-cleanup-capture") >= 0,
            "cleanup-reset-clears-capture",
            "Request/Install/Uninstall/flow-rebuild must drop an earlier pass: "
                + (failure == null ? "<none>" : failure));
        ProjectileInstanceArenaObservation withoutRoom = floor.Snapshot(2, floor.LivePrototypes());
        withoutRoom.Room = null;
        ProjectileInstanceArenaCleanupContract.Reset();
        ProjectileInstanceArenaCleanupContract.Observe(withoutRoom);
        Check(ProjectileInstanceArenaCleanupContract.Capture == null
            && ProjectileInstanceArenaCleanupContract.State != null
            && ProjectileInstanceArenaCleanupContract.State.StartsWith("invalid:", StringComparison.Ordinal),
            "cleanup-observation-without-room-refused",
            "a snapshot that names no room must never become a capture: "
                + ProjectileInstanceArenaCleanupContract.Describe());
        ProjectileInstanceArenaCleanupContract.Reset();
        ProjectileInstanceArenaCleanupContract.Observe(null);
        Check(ProjectileInstanceArenaCleanupContract.Capture == null
            && ProjectileInstanceArenaCleanupContract.State != null
            && ProjectileInstanceArenaCleanupContract.State.StartsWith("invalid:", StringComparison.Ordinal),
            "cleanup-missing-observation-refused",
            "a missing observation must invalidate, not pass: " + ProjectileInstanceArenaCleanupContract.Describe());

        // ---- the numeric mirror of the game enum the plain half has to carry
        Check(ProjectileInstanceArenaCleanupContract.EntranceCategory == 7,
            "cleanup-plan-entrance-category-pinned",
            "the contract constant must stay the measured PrototypeDungeonRoom.RoomCategory.ENTRANCE value 7, got "
                + ProjectileInstanceArenaCleanupContract.EntranceCategory);
        ProjectileInstanceArenaCleanupContract.Reset();
    }

    private sealed class PrivateCleanup
    {
        public int Advances;
        private IEnumerator PostDungeonGenerationCleanup()
        {
            Advances++;
            yield return null;
        }
        public IEnumerator PostDungeonGenerationCleanup(int ignored) { yield break; }
    }

    private sealed class PublicCleanup
    {
        public IEnumerator PostDungeonGenerationCleanup() { yield break; }
    }

    private sealed class WrongCleanupReturn
    {
        private IEnumerable PostDungeonGenerationCleanup() { yield break; }
    }

    private sealed class WrongCleanupParameters
    {
        private IEnumerator PostDungeonGenerationCleanup(int ignored) { yield break; }
    }

    private sealed class StaticCleanup
    {
        private static IEnumerator PostDungeonGenerationCleanup() { yield break; }
    }

    private sealed class GenericCleanup
    {
        private IEnumerator PostDungeonGenerationCleanup<T>() { yield break; }
    }

    private static void CleanupMethodContract()
    {
        MethodInfo method = null;
        try { method = ProjectileInstanceArenaCleanupContract.ResolveCleanupMethod(typeof(PrivateCleanup)); }
        catch (MissingMethodException) { }
        Check(method != null && method.IsPrivate && !method.IsStatic
            && method.GetParameters().Length == 0 && method.ReturnType == typeof(IEnumerator),
            "cleanup-resolver-private-overload", "the real resolver must select the private no-argument iterator");
        PrivateCleanup target = new PrivateCleanup();
        IEnumerator iterator = method == null ? null : method.Invoke(target, null) as IEnumerator;
        Check(iterator != null && target.Advances == 0, "cleanup-resolver-does-not-advance",
            "resolving and creating the iterator must not run the native cleanup body");
        Check(iterator != null && iterator.MoveNext() && target.Advances == 1,
            "cleanup-resolver-iterator-executable", "the resolved iterator must execute only when advanced");
        MethodInfo publicMethod = ProjectileInstanceArenaCleanupContract.ResolveCleanupMethod(typeof(PublicCleanup));
        Check(publicMethod != null && publicMethod.IsPublic, "cleanup-resolver-public-compatible",
            "an otherwise identical public method remains supported");
        Type[] invalid = { typeof(object), typeof(WrongCleanupReturn), typeof(WrongCleanupParameters),
            typeof(StaticCleanup), typeof(GenericCleanup) };
        string[] names = { "missing", "wrong-return", "wrong-parameters", "static", "generic" };
        for (int i = 0; i < invalid.Length; i++)
        {
            bool rejected = false;
            try { ProjectileInstanceArenaCleanupContract.ResolveCleanupMethod(invalid[i]); }
            catch (MissingMethodException) { rejected = true; }
            Check(rejected, "cleanup-resolver-rejects-" + names[i], "an invalid cleanup target was accepted");
        }
        bool nullRejected = false;
        try { ProjectileInstanceArenaCleanupContract.ResolveCleanupMethod(null); }
        catch (ArgumentNullException) { nullRejected = true; }
        Check(nullRejected, "cleanup-resolver-rejects-null", "a missing declaring type was accepted");
    }

    private static void SourceContract(string probePath, string arenaPath, string instancePath,
        string runnerPath, string wrapperPath)
    {
        string probe = ReadSource(probePath, "probe-source-readable");
        string arena = ReadSource(arenaPath, "arena-source-readable");
        string instance = ReadSource(instancePath, "instance-source-readable");
        string runner = ReadSource(runnerPath, "runner-source-readable");
        string wrapper = ReadSource(wrapperPath, "wrapper-source-readable");
        if (failures > 0) return;

        // ---- archive identity: this helper is what makes the arena buildable offline and in the probe
        Check(arena.IndexOf("public static class ProjectileInstanceArenaPlan") >= 0
            && arena.IndexOf("#if !ETGM_ARENA_PLAN_ONLY") >= 0
            && arena.IndexOf("public static class ProjectileInstanceArena") >= 0, "arena-both-halves-present",
            "the plan half and the Unity half must live in the same real source file");
        Check(arena.IndexOf("using Dungeonator;") > arena.IndexOf("#if !ETGM_ARENA_PLAN_ONLY")
            && arena.IndexOf("using UnityEngine;") > arena.IndexOf("#if !ETGM_ARENA_PLAN_ONLY"), "arena-unity-usings-guarded",
            "Unity assemblies must be excluded from the plan-only compile");

        // ---- wiring time: prototype exists before the hook is installed, and the hook is the
        // generator's own public AssignFlow, i.e. before the builder and before the product layout.
        int prototypeBuild = arena.IndexOf("prototype = BuildPrototype();");
        int hookInstall = arena.IndexOf("hooks.Patch(ctor,");
        Check(prototypeBuild >= 0 && hookInstall > prototypeBuild, "arena-prototype-before-hook",
            "prototypeBuild=" + prototypeBuild + " hookInstall=" + hookInstall);
        Check(arena.IndexOf("typeof(LoopDungeonGenerator).GetConstructor(new Type[] { typeof(Dungeon), typeof(int) })") >= 0,
            "arena-hook-targets-generator-constructor", "the hook must be the generator's own constructor");
        string postfix = Section(arena, "public static void Postfix(LoopDungeonGenerator", "private static PrototypeDungeonRoom ExitRoomOf");
        Check(postfix.IndexOf("__instance.AssignFlow(flow);") >= 0
            && postfix.IndexOf("if (!Enabled || __instance == null || prototype == null) return;") >= 0,
            "arena-hook-assigns-own-flow", "the generator hook must assign the fixture flow through AssignFlow");
        Check(arena.IndexOf("typeof(PrototypeDungeonRoom).") < 0 && arena.IndexOf("area.prototypeRoom =") < 0,
            "arena-does-not-patch-generated-rooms",
            "the arena must be built as a prototype/flow, not written into an already generated room");
        Check(arena.IndexOf("IsClient") < 0 && arena.IndexOf("NativeFloorReady") < 0
            && arena.IndexOf("WarpToPoint") < 0 && arena.IndexOf("PreventAllDamage") < 0
            && arena.IndexOf("IsVulnerable") < 0, "arena-no-readiness-or-teleport-shortcut",
            "the arena must not branch per peer, force readiness, teleport or disable damage/collision");
        Check(arena.IndexOf("__0.name.IndexOf(\"foyer\", StringComparison.OrdinalIgnoreCase)") >= 0
            && arena.IndexOf("FloorPrefabCastle") >= 0 && arena.IndexOf("FloorPrefabGungeon") >= 0,
            "arena-floor-scope", "the flow may only replace the castle/gungeon floor generation, never the foyer");

        // ---- prototype contract: identity, empty floor, decorations off, exits derived natively.
        // The prototype must take its whole identity from the *selected layout*, which is the object
        // that carries the geometry, so the room built and the room both peers publish cannot drift.
        Check(arena.IndexOf("ProjectileInstanceArenaPlan.Layout layout = ProjectileInstanceArenaPlan.Current;") >= 0
            && arena.IndexOf("room.name = layout.RoomName;") >= 0
            && arena.IndexOf("room.GUID = layout.GuidText();") >= 0
            && arena.IndexOf("room.category = PrototypeDungeonRoom.RoomCategory.ENTRANCE;") >= 0
            && arena.IndexOf("room.Width = layout.Width;") >= 0
            && arena.IndexOf("room.Height = layout.Height;") >= 0
            && arena.IndexOf("int x = layout.ExitCellX0 + i;") >= 0,
            "arena-prototype-identity", "the prototype must take its whole identity from the selected layout");
        Check(arena.IndexOf("room.allowFloorDecoration = false;") >= 0
            && arena.IndexOf("room.allowWallDecoration = false;") >= 0, "arena-decorations-off",
            "the arena must not allow floor/wall decoration");
        // ---- the runtime's only layout decision. Request is the single runtime entry: it must select
        // from the admission table using the very instance id it just validated, and nothing else may
        // write the selected layout, so the prototype, the published identity line and the self-check
        // cannot fall back to another room behind the table's back.
        string requestEntry = Section(arena,
            "public static bool Request(string value, string instanceId, Action<string> log)",
            "private static bool Install()");
        Check(CountOf(arena, "current = LayoutFor(instanceId);") == 1
            && CountOf(arena, "ProjectileInstanceArenaPlan.SelectFor(") == 1
            && requestEntry.IndexOf("ProjectileInstanceArenaPlan.SelectFor(instanceId);") >= 0
            && requestEntry.IndexOf("ProjectileInstanceArenaPlan.SelectFor(instanceId);")
                < requestEntry.IndexOf("return Install();"),
            "arena-runtime-entry-selects-from-the-admission-table",
            "the runtime entry must select its layout from the admission table before installing");
        Check(arena.IndexOf("new PrototypeDungeonRoomCellData(string.Empty, CellType.FLOOR)") >= 0
            && arena.IndexOf("!layout.CellIsFloor(x, y)") >= 0, "arena-cells-all-open-floor",
            "every prototype cell must be open floor or the build must fail");
        Check(arena.IndexOf("room.exitData.AddExitPosition(") >= 0
            && arena.IndexOf("room.exitData.exits.Count != ProjectileInstanceArenaPlan.ExitCount") >= 0,
            "arena-exit-derived-and-checked",
            "exits must go through the native AddExitPosition and their count must be verified");
        Check(arena.IndexOf("room.roomEvents = new List<RoomEventDefinition>();") >= 0, "arena-never-seals",
            "the arena must not declare seal/unseal events");
        Check(arena.IndexOf("UnityEngine.Random.State random = UnityEngine.Random.state;") >= 0
            && arena.IndexOf("finally { UnityEngine.Random.state = random; }") >= 0, "arena-native-random-restored",
            "UpdatePrecalculatedData reseeds the global RNG and must be bracketed by a state restore");

        // ---- lifecycle: only fixture-owned objects, only this helper's own Harmony owner
        Check(arena.IndexOf("HookOwner = \"com.local.etg.realplay.arena33\"") >= 0
            && CountOf(arena, "hooks.UnpatchSelf();") == 1, "arena-own-hook-owner",
            "release must detach exactly this helper's own owner");
        string uninstall = Section(arena, "public static void Uninstall()", "public static bool Validate(RoomHandler");
        Check(CountOf(uninstall, "UnityEngine.Object.Destroy(item);") == 1
            && CountOf(uninstall, "owned.Clear();") == 1
            && CountOf(arena, "UnityEngine.Object.Destroy(") == 1
            && arena.IndexOf("DestroyImmediate") < 0, "arena-ownership-release",
            "release must destroy exactly the registered fixture objects once and clear the registry");
        Check(arena.IndexOf("owned.Add(room);") > arena.IndexOf("ScriptableObject.CreateInstance<PrototypeDungeonRoom>()")
            && arena.IndexOf("owned.Add(room);") < arena.IndexOf("ProjectileInstanceArenaPlan.Layout layout = ProjectileInstanceArenaPlan.Current;"),
            "arena-prototype-owned-at-creation",
            "a half-built prototype must be registered before any throw-prone step");
        Check(arena.IndexOf("owned.Add(flow);") > arena.IndexOf("ScriptableObject.CreateInstance<DungeonFlow>()")
            && arena.IndexOf("owned.Add(flow);") < arena.IndexOf("flow.subtypeRestrictions ="),
            "arena-flow-owned-at-creation",
            "a flow built for a failing generation must be registered before the node work");
        Check(CountOf(arena, "assignedFlow = flow;") == 1 && CountOf(arena, "private static readonly List<UnityEngine.Object> owned") == 1,
            "arena-single-current-flow-reference",
            "the current-flow pointer is only a view; ownership stays in the registry");
        Check(arena.IndexOf("public static bool Validate(RoomHandler room, out string failure, out int roomIndex, out int prototypeIndex)") >= 0
            && arena.IndexOf("ProjectileInstanceArenaObservation live = LiveObservation(room);") >= 0
            && arena.IndexOf("ProjectileInstanceArenaCleanupContract.Evaluate(live, prototype, out failure, out roomIndex, out prototypeIndex);") >= 0
            && arena.IndexOf("observation.PrototypeIndex = PrototypeIndex(data, prototype);") >= 0,
            "arena-validate-identity-and-index",
            "the measured room must be judged against the cleanup capture, and the layout index must be taken while the prototypes were still live");

        // ---- g143/g146: the identity is captured at the native cleanup. The hook must stay a
        // read-only postfix on the no-argument iterator stub; the product already postfixes the same
        // method to wrap its result, so this hook may not declare `__result`.
        string captureHook = Section(arena, "public static void CleanupPostfix(Dungeon", "private static void CaptureAtCleanup(Dungeon");
        Check(captureHook.IndexOf("if (!Enabled || prototype == null) return;") >= 0
            && captureHook.IndexOf("CaptureAtCleanup(__instance);") >= 0
            && captureHook.IndexOf("__result") < 0
            && captureHook.IndexOf("__0") < 0, "arena-cleanup-hook-is-read-only-postfix",
            "the capture hook must be a read-only postfix that cannot replace the native enumerator");
        Check(arena.IndexOf("MethodInfo cleanup = ProjectileInstanceArenaCleanupContract.ResolveCleanupMethod(typeof(Dungeon));") >= 0
            && arena.IndexOf("hooks.Patch(cleanup, null, new HarmonyMethod(typeof(ProjectileInstanceArena).GetMethod(\"CleanupPostfix\")), null);") >= 0,
            "arena-cleanup-hook-installed",
            "the native install must use the same executable resolver as the offline contract");
        string capture = Section(arena, "private static void CaptureAtCleanup(Dungeon", "public static bool IsGeneratedEntrance");
        Check(CountOf(capture, "ProjectileInstanceArenaCleanupContract.IgnoreCleanup(dungeon, data);") == 2
            && capture.IndexOf("ProjectileInstanceArenaCleanupContract.Observe(observation);") >= 0
            && capture.IndexOf("ProjectileInstanceArenaCleanupContract.Fail(\"cleanup-capture-exception:") >= 0
            && capture.IndexOf("catch (Exception error)") >= 0
            && capture.IndexOf("area.prototypeRoom =") < 0
            && capture.IndexOf("Destroy(") < 0
            && capture.IndexOf("MoveNext") < 0
            && capture.IndexOf("AssignFlow") < 0, "arena-cleanup-capture-read-only-and-guarded",
            "capturing must read the live room only, ignore foreign floors, invalidate on failure and never resume or reorder native work");
        Check(CountOf(arena, "ProjectileInstanceArenaCleanupContract.Reset();") == 4
            && Section(arena, "public static bool Request(string value, string instanceId, Action<string> log)", "private static bool Install()")
                .IndexOf("ProjectileInstanceArenaCleanupContract.Reset();") >= 0,
            "arena-capture-cleared-per-generation",
            "Request, Install, Uninstall and every rebuilt flow must drop a previous capture instead of carrying it forward");

        // ---- probe wiring: argument read + refusal + install in Awake, release in Finish
        Check(probe.IndexOf("projectileArenaArgument = Arg(ProjectileInstanceArenaPlan.RequestArgument);") >= 0,
            "probe-reads-arena-argument", "the probe must read its own arena argument");
        Check(probe.IndexOf("The deterministic fixture arena is admitted only for instance '") >= 0
            && probe.IndexOf("if (ProjectileInstanceArenaPlan.IsRequested(projectileArenaArgument)") >= 0,
            "probe-refuses-wrong-instance", "a wrong instance must be refused at the probe boundary");
        Check(probe.IndexOf("!ProjectileInstanceArena.Request(projectileArenaArgument, projectileInstanceId") >= 0
            && probe.IndexOf("\"The deterministic fixture arena could not be installed: \"") >= 0,
            "probe-arena-install-hard-fail", "a requested arena that cannot be installed must exit, not continue");
        int probeArenaInstall = probe.IndexOf("ProjectileInstanceArena.Request(projectileArenaArgument");
        int probeObservation = probe.IndexOf("InstallProjectileInstanceDiagnostics(observation);");
        int probeAwakeEnd = probe.IndexOf("public static void ClampProbeResolution");
        Check(probeArenaInstall > 0 && probeObservation > probeArenaInstall && probeAwakeEnd > probeObservation,
            "probe-arena-installed-in-awake-before-observation",
            "arena=" + probeArenaInstall + " observation=" + probeObservation + " awakeEnd=" + probeAwakeEnd);
        string finish = Section(probe, "private void Finish(string result)", "private static bool ProbeGraphicsMatches");
        Check(finish.IndexOf("ProbePlatformIsolation.Record(output);") >= 0
            && finish.IndexOf("ProjectileInstanceArena.Uninstall();") >= finish.IndexOf("ProbePlatformIsolation.Record(output);")
            && finish.IndexOf("Log(result);") > finish.IndexOf("ProjectileInstanceArena.Uninstall();")
            && finish.IndexOf("Application.Quit();") > finish.IndexOf("ProjectileInstanceArena.Uninstall();"),
            "probe-arena-released-once-in-finish",
            "release must sit in Finish, after the run outcome exists and before the probe quits");

        // ---- instance fixture: loud failure, no fallback, everything else preserved
        Check(CountOf(instance, "instanceArenaIdentityOk = ProjectileInstanceArena.Validate(") == 1,
            "instance-arena-validated-once", "identity must come from the arena helper exactly once");
        Check(instance.IndexOf("InstanceFatal(instanceArenaIdentityOk, \"FAIL_ARENA\"") >= 0
            && instance.IndexOf("InstanceFatal(instanceArenaEntrance, \"FAIL_ARENA\"") >= 0,
            "instance-arena-fail-loud", "an arena identity mismatch must fail as FAIL_ARENA");
        int validateCall = instance.IndexOf("instanceArenaIdentityOk = ProjectileInstanceArena.Validate(");
        int firstYield = instance.IndexOf("yield return Wait(\"projectile instance source registered by product\"");
        int fire = instance.IndexOf("instanceSource.Initialize();");
        Check(validateCall > 0 && firstYield > validateCall && fire > validateCall,
            "instance-arena-checked-before-yield-and-fire",
            "validate=" + validateCall + " firstYield=" + firstYield + " fire=" + fire);
        Check(instance.IndexOf("evidence.arenaRequested = instanceArenaRequested;") >= 0
            && instance.IndexOf("evidence.arenaIdentity = instanceArenaIdentity;") >= 0
            && instance.IndexOf("evidence.arenaLayoutHash = instanceArenaLayoutHash;") >= 0
            && instance.IndexOf("evidence.arenaRoomIndex = instanceArenaRoomIndex;") >= 0
            && instance.IndexOf("evidence.arenaPrototypeIndex = instanceArenaPrototypeIndex;") >= 0
            && instance.IndexOf("evidence.arenaOwnership =") >= 0, "instance-arena-in-evidence",
            "both peers must publish the arena identity and layout index");
        Check(instance.IndexOf("InstanceFatal(!player.healthHaver.PreventAllDamage, \"NOT_OBSERVED\"") >= 0
            && instance.IndexOf("healthHaver.IsVulnerable = false") < 0, "instance-damage-authority-preserved",
            "damage authority must stay on and may not be switched off to pass the arena");
        Check(instance.IndexOf("bulletBank.OnBulletSpawned += OnInstanceBulletSpawned") >= 0
            && instance.IndexOf("AttackBehaviors") >= 0
            && instance.IndexOf("AddComponent<BulletScriptSource>()") >= 0
            && instance.IndexOf("new BulletScriptSelector") < 0, "instance-original-script-preserved",
            "the original bank/selector/script entry must stay untouched by the arena change");
        Check(instance.IndexOf("ring <= 4") >= 0 && instance.IndexOf("angle < 36") >= 0
            && instance.IndexOf("bool accepted = minimum >= instanceRequiredClearance && observerClearance >= 2f") >= 0
            && instance.IndexOf("projectile instance final arena clearance") >= 0,
            "instance-lane-and-final-clearance-preserved",
            "the bounded lane search and the final native clearance pre-check must remain");

        // ---- runner: default off, wrong instance rejected, argument only for the admitted entry
        Check(runner.IndexOf("[switch]$ProjectileInstanceArena") >= 0
            && runner.IndexOf("[switch]$ProjectileInstanceArena =") < 0, "runner-arena-switch-default-off",
            "the arena switch must exist and must not default to on");
        Check(runner.IndexOf("if ($ProjectileInstanceArena -and $ProjectileInstance -cne 'bashellisk-side-wave') {") >= 0
            && runner.IndexOf("The deterministic fixture arena is admitted only for the bashellisk-side-wave instance.") >= 0,
            "runner-arena-wrong-instance-rejected", "the runner must refuse the arena for any other instance");
        int arenaArg = runner.IndexOf("if ($ProjectileInstanceArena) { $argsList += @('-etgm-projectile-arena','true') }");
        int caseBlockEnd = runner.IndexOf("'-etgm-projectile-fps',$ProjectileFrameRate.ToString(),'-etgm-godmode','false')");
        int screenshotArg = runner.IndexOf("$argsList += @('-etgm-screenshot-capture',$ScreenshotCapture)");
        Check(arenaArg > caseBlockEnd && arenaArg < screenshotArg, "runner-arena-argument-gated",
            "arena=" + arenaArg + " caseBlockEnd=" + caseBlockEnd + " screenshot=" + screenshotArg);
        Check(runner.IndexOf("'RealPlayProjectileInstanceArena.cs','projectile-cases.json'") >= 0
            && runner.IndexOf("(Join-Path $inputs 'RealPlayProjectileInstanceArena.cs') `") >= 0,
            "runner-arena-source-frozen-and-compiled",
            "the arena source must be frozen into the run inputs and compiled into the fixture");
        Check(runner.IndexOf("projectileInstanceArena=[bool]$ProjectileInstanceArena;") >= 0, "runner-arena-receipt",
            "the runner receipt must record whether the arena was requested");

        // ---- wrapper: always requests the arena and verifies both ends
        Check(wrapper.IndexOf("'-ProjectileInstance',$Instance,'-ProjectileInstanceArena','-ProjectileSeconds',$Seconds") >= 0,
            "wrapper-requests-arena", "the admitted wrapper must request the arena");
        Check(CountOf(wrapper, "function Assert-NativeArenaIdentity") == 1, "wrapper-arena-check-exists",
            "the wrapper must own exactly one arena identity check");
        string arenaCheck = Section(wrapper, "function Assert-NativeArenaIdentity", "Assert-NativeArenaIdentity -Native");
        Check(arenaCheck.IndexOf("$peer.arenaRequested -ne $true") >= 0
            && arenaCheck.IndexOf("$peer.arenaIdentityOk -ne $true") >= 0
            && arenaCheck.IndexOf("$peer.arenaEntrance -ne $true") >= 0
            && arenaCheck.IndexOf("$pair.host -cne $pair.client") >= 0
            && arenaCheck.IndexOf("FAIL_ARENA_IDENTITY") >= 0, "wrapper-arena-identity-enforced",
            "both ends must prove the fixture arena, its entrance role and the same layout index");
        Check(wrapper.IndexOf("Assert-NativePeerIdentity -Native $native") >= 0
            && wrapper.IndexOf("Assert-NativeArenaIdentity -Native $native -Instance $Instance -Receipt $receipt") >
                wrapper.IndexOf("Assert-NativePeerIdentity -Native $native"), "wrapper-arena-check-invoked",
            "the arena check must run in the success path after the world-id check");
        Check(wrapper.IndexOf("arenaRequested=$false; arenaIdentityMatch=$false") >= 0, "wrapper-arena-receipt",
            "the wrapper receipt must start with the arena fields unproven");
        Check(wrapper.IndexOf("SkipArena") < 0 && wrapper.IndexOf("NoArenaIdentity") < 0, "wrapper-arena-not-skippable",
            "the wrapper must not carry an escape hatch around the arena check");
    }

    private static string ReadSource(string path, string name)
    {
        try
        {
            Check(File.Exists(path), name, "missing source: " + path);
            if (!File.Exists(path)) return string.Empty;
            string text = File.ReadAllText(path);
            if (text.Length == 0) Check(false, name, "empty source: " + path);
            return text;
        }
        catch (Exception error)
        {
            Check(false, name, "unreadable source " + path + ": " + error.GetType().Name);
            return string.Empty;
        }
    }

    private static int CountOf(string text, string needle)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(needle)) return 0;
        int count = 0, at = 0;
        while ((at = text.IndexOf(needle, at, StringComparison.Ordinal)) >= 0)
        {
            count++;
            at += needle.Length;
        }
        return count;
    }

    private static string Section(string text, string from, string to)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        int start = text.IndexOf(from, StringComparison.Ordinal);
        if (start < 0) return string.Empty;
        int end = text.IndexOf(to, start + from.Length, StringComparison.Ordinal);
        return end < 0 ? text.Substring(start) : text.Substring(start, end - start);
    }
}
