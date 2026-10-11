using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;

public sealed class HostRestartStaticObjectsHarness
{
    private const string Objects = "room\tMinorBreakable\tCurse Pot\t37.250\t224.750\n";
    private const string Candle = "trap\tMinorBreakable\tCandle\t60.612\t189.491\n";
    private readonly string root = "fixture";
    private string role, scenario;
    private float clock;

    private sealed class WaitForSeconds
    {
        public readonly float seconds;
        public WaitForSeconds(float value) { seconds = value; }
    }

    private static class File
    {
        public static readonly Dictionary<string, string> text = new Dictionary<string, string>();
        public static void WriteAllText(string path, string value) { text[path] = value; }
        public static string ReadAllText(string path) { return text[path]; }
    }

    private static class GameManager { public static readonly Manager Instance = new Manager(); }
    private sealed class Manager
    {
        public readonly Dungeon Dungeon = new Dungeon();
        public Definition GetLastLoadedLevelDefinition() { return new Definition(); }
    }
    private sealed class Dungeon { public readonly Data data = new Data(); }
    private sealed class Data { public readonly List<int> rooms = new List<int>(new int[23]); }
    private sealed class Definition { public string dungeonSceneName = "tt5"; }

    private static string TopologyHash() { return "19602:9C1E955D"; }
    private static void Check(bool pass, string message)
    {
        if (!pass) throw new InvalidOperationException(message);
    }
    private object Barrier(string name) { return name; }
    private void WriteStaticObjects(int floor, string stage = "objects")
    {
        string rows = scenario == "missing-object" ? "" : Objects;
        if (clock < 0.4f || scenario == "persistent-extra") rows += Candle;
        File.WriteAllText(Path.Combine(root, role + "-resumed-" + stage + floor + ".tsv"), rows);
    }

    private IEnumerator Observe()
    {
        uint layout = 646279870;
        /* STATIC_SNAPSHOT_OBSERVER */
    }

    private static bool RunCase(string role, string scenario)
    {
        // File, clock and native animation are fixtures; the projected coroutine and equality gates are real.
        HostRestartStaticObjectsHarness probe = new HostRestartStaticObjectsHarness {
            role = role, scenario = scenario
        };
        File.text.Clear();
        string peer = role == "A" ? "B" : "A";
        File.WriteAllText(Path.Combine(probe.root, peer + "-resumed-objects2.tsv"), Objects);
        File.WriteAllText(Path.Combine(probe.root, peer + "-host-resumed-floor2.tsv"),
            scenario == "wrong-topology" ? "wrong" : "268572BE\t23\ttt5\t19602:9C1E955D");
        bool rejected = false;
        try
        {
            IEnumerator observer = probe.Observe();
            int steps = 0;
            while (observer.MoveNext())
            {
                if (++steps > 20) throw new InvalidOperationException("unbounded observer fixture");
                WaitForSeconds wait = observer.Current as WaitForSeconds;
                if (wait != null) probe.clock += wait.seconds;
            }
        }
        catch (InvalidOperationException) { rejected = true; }
        return scenario == "animation-in-flight" ? !rejected : rejected;
    }

    public static string[] Run()
    {
        List<string> result = new List<string>();
        foreach (string role in new[] { "A", "B" })
            foreach (string scenario in new[] {
                "animation-in-flight", "persistent-extra", "missing-object", "wrong-topology"
            })
                result.Add((RunCase(role, scenario) ? "PASS " : "FAIL ") + role + "-" + scenario);
        return result.ToArray();
    }
}
