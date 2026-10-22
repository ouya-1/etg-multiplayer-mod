// #245 lane-245-a1 offline stub/assertions for the walk-failure attribution helpers extracted from
// tests/RealPlayFloorProgressionInstance.cs. Compiled by tests/test_floor_progression_walk_failure.ps1
// with the Framework csc (-langversion:5); never loaded by the game.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

public partial class RealPlayProbe
{
    internal static int annotateCalls;
    internal static string annotatePhase = "";

    // Mirrors the real method's contract: non-walk TimeoutExceptions return (the pump rethrows the
    // original), walk prefixes are annotated and then throw through the fixture's own failure path.
    private void AnnotateProgressionWalkTimeout(int floor, string phase, TimeoutException error)
    {
        annotateCalls++;
        annotatePhase = phase;
        if (error == null || !error.Message.StartsWith("Combat native room walk ", StringComparison.Ordinal))
            return;
        throw new InvalidOperationException("annotated floor="
            + floor.ToString(CultureInfo.InvariantCulture) + " phase=" + phase + " " + error.Message);
    }

    private sealed class FakeStep : IEnumerator
    {
        private readonly object[] items;
        private int index = -1;

        public FakeStep(object[] values) { items = values; }

        public object Current
        {
            get { return index >= 0 && index < items.Length ? items[index] : null; }
        }

        public bool MoveNext()
        {
            index++;
            if (index >= items.Length) return false;
            TimeoutException timeout = items[index] as TimeoutException;
            if (timeout != null) throw timeout;
            return true;
        }

        public void Reset() { index = -1; }
    }

    private List<object> PumpToList(IEnumerator root, string phase)
    {
        List<object> values = new List<object>();
        IEnumerator pump = PumpProgression(root, phase, 4);
        while (pump.MoveNext()) values.Add(pump.Current);
        return values;
    }

    private static int Main(string[] args)
    {
        int failures = 0;
        Action<bool, string> check = delegate(bool condition, string name)
        {
            if (condition) return;
            failures++;
            Console.WriteLine("FAIL " + name);
        };

        // ---- classification (three walk prefixes, nothing else) ----
        check(ProgressionWalkKind("Combat native room walk Connector_SpookyCatacomb_002")
            == "walk-room-deadline", "kind-room-walk");
        check(ProgressionWalkKind("Combat walk fallback exhausted room=Gungeon_Joe_Trap_004")
            == "walk-fallback-exhausted", "kind-fallback");
        check(ProgressionWalkKind("Combat room did not clear Boss_Foyer") == "room-clear-timeout",
            "kind-room-clear");
        check(ProgressionWalkKind("barrier-floor-4") == "", "kind-barrier-empty");
        check(ProgressionWalkKind("TIMEDOUT A") == "", "kind-runner-empty");
        check(ProgressionWalkKind("") == "", "kind-empty");

        // ---- key/value parsing (space inside parentheses) ----
        string detail = "751.20 COMBAT-WALK-FAILED reason=room-deadline "
            + "room=Connector_SpookyCatacomb_002 target=Hollow_Wizards_First_Rule_001 "
            + "goal=(84.5, 174.5) nearest=(59.5, 184.5) next=Hollow_Wizards_First_Rule_001 "
            + "door=IronWoodDoor(Clone)@(62.0, 185.0, 185.0) sealed=False";
        check(ProgressionValue(detail, "room") == "Connector_SpookyCatacomb_002", "value-room");
        check(ProgressionValue(detail, "goal") == "(84.5, 174.5)", "value-goal");
        check(ProgressionValue(detail, "nearest") == "(59.5, 184.5)", "value-nearest");
        check(ProgressionValue(detail, "door") == "IronWoodDoor(Clone)@(62.0, 185.0, 185.0)",
            "value-door");
        check(ProgressionValue(detail, "sealed") == "False", "value-sealed");
        check(ProgressionValue(detail, "missing") == "", "value-missing");
        check(ProgressionLastPosition("751.30 COMBAT-WALK-STALL-RECOVER level=1 "
            + "from=(170.0, 110.0) to=(168.5, 112.1) reason=no-gain stop=(168.5, 112.1)", "")
            == "(168.5, 112.1)", "last-position-stop");

        // ---- log tail read + last-line selection ----
        string dir = args.Length > 0 ? args[0] : Path.GetTempPath();
        string logPath = Path.Combine(Path.GetTempPath(), "fpi-walk-failure-tail-"
            + System.Diagnostics.Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture) + ".log");
        List<string> lines = new List<string>();
        for (int i = 0; i < 400; i++) lines.Add("line-" + i.ToString(CultureInfo.InvariantCulture) + " filler");
        lines.Add("999.00 COMBAT-WALK-FAILED reason=room-deadline room=Connector_SpookyCatacomb_002");
        File.WriteAllLines(logPath, lines.ToArray(), new UTF8Encoding(false));
        string tail = ProgressionReadLogTail(logPath, 4096);
        check(tail.Length > 0 && tail.IndexOf("COMBAT-WALK-FAILED", StringComparison.Ordinal) >= 0,
            "tail-contains-marker");
        check(tail.Length <= 4096, "tail-bounded");
        check(ProgressionLastLogLine("a COMBAT-WALK-FAILED one\nb COMBAT-WALK-FAILED two\n",
            "COMBAT-WALK-FAILED") == "b COMBAT-WALK-FAILED two", "last-log-line");
        File.Delete(logPath);

        // ---- pump semantics: flat, nested, exception, completion ----
        RealPlayProbe probe = new RealPlayProbe();
        annotateCalls = 0;
        List<object> flat = probe.PumpToList(
            new FakeStep(new object[] { "flat-a", "flat-b" }), "boss-approach");
        check(flat.Count == 2, "pump-flat-count");
        check(flat.Count == 2 && (string)flat[0] == "flat-a" && (string)flat[1] == "flat-b",
            "pump-flat-values");
        check(annotateCalls == 0, "pump-flat-no-annotate");

        annotateCalls = 0;
        FakeStep nested = new FakeStep(new object[] { "nested-a" });
        List<object> nestedValues = probe.PumpToList(
            new FakeStep(new object[] { "root-a", nested, "root-b" }), "boss-room");
        check(nestedValues.Count == 3, "pump-nested-count");
        check(nestedValues.Count == 3 && (string)nestedValues[0] == "root-a"
            && (string)nestedValues[1] == "nested-a" && (string)nestedValues[2] == "root-b",
            "pump-nested-values");

        annotateCalls = 0;
        bool annotated = false;
        try { probe.PumpToList(new FakeStep(new object[] { new TimeoutException(
            "Combat native room walk Connector_SpookyCatacomb_002") }), "boss-approach"); }
        catch (InvalidOperationException error)
        {
            annotated = error.Message.IndexOf("phase=boss-approach", StringComparison.Ordinal) >= 0;
        }
        check(annotated, "pump-walk-timeout-annotated");
        check(annotateCalls == 1, "pump-walk-timeout-once");

        annotateCalls = 0;
        bool rethrown = false;
        try { probe.PumpToList(new FakeStep(new object[] { new TimeoutException("barrier-floor-4") }), "clear-floor"); }
        catch (TimeoutException) { rethrown = true; }
        check(rethrown, "pump-nonwalk-timeout-rethrown");
        check(annotateCalls == 1, "pump-nonwalk-timeout-annotate-called");

        annotateCalls = 0;
        List<object> empty = probe.PumpToList(new FakeStep(new object[0]), "clear-floor");
        check(empty.Count == 0, "pump-empty-completes");

        // ---- frozen fixtures stay parseable from the fixture directory ----
        if (args.Length > 0)
        {
            string walk1010 = File.ReadAllLines(Path.Combine(dir, "room-walk-1010.log.txt"))[0];
            string fallback1230 = File.ReadAllLines(Path.Combine(dir, "fallback-1230.log.txt"))[0];
            check(walk1010.IndexOf("Combat native room walk Connector_SpookyCatacomb_002",
                StringComparison.Ordinal) >= 0, "fixture-1010-walk-text");
            check(fallback1230.IndexOf("Combat walk fallback exhausted room=Gungeon_Joe_Trap_004",
                StringComparison.Ordinal) >= 0, "fixture-1230-fallback-text");
            int marker = fallback1230.IndexOf("room=", StringComparison.Ordinal);
            int roomEnd = fallback1230.IndexOf(' ', marker);
            check(roomEnd > marker, "fixture-1230-room-readable");
        }

        if (failures > 0)
        {
            Console.WriteLine("FAIL floor-progression walk failure assertions=" + failures);
            return 1;
        }
        Console.WriteLine("PASS floor-progression walk failure assertions");
        return 0;
    }
}
