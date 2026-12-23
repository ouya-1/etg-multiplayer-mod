using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Web.Script.Serialization;

public static class R1InputContractTests
{
    private static Action<bool, string, string> check;
    private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

    public static void Run(string output, string assets, Action<bool, string, string> assert)
    {
        check = assert;
        string mutations = Path.Combine(output, "input-counterexamples");
        Directory.CreateDirectory(mutations);
        AssetTests(assets, mutations);
        CatalogTests(mutations);
        AuthoringTests(mutations);
        EvidenceTests(mutations);
        ControllerTests(Path.Combine(output, "controller-loopback"));
        InvalidControllerTests(Path.Combine(output, "controller-invalid"));
    }

    private static void Reject(Action action, string name, string expected)
    {
        string error = "";
        try { action(); }
        catch (ArgumentException e) { error = e.Message; }
        catch (InvalidOperationException e) { error = e.Message; }
        catch (InvalidDataException e) { error = e.Message; }
        catch (IOException e) { error = e.Message; }
        check(error.Length > 0 && error.IndexOf(expected, StringComparison.OrdinalIgnoreCase) >= 0, name, error);
    }

    private static string Write(string directory, string name, object value)
    {
        string path = Path.Combine(directory, name);
        R1Evidence.WriteOnce(path, Json.Serialize(value));
        return path;
    }

    private static TestDungeonAssets.Room Clone(TestDungeonAssets.Room room)
    {
        return Json.Deserialize<TestDungeonAssets.Room>(Json.Serialize(room));
    }

    private static void AssetTests(string assets, string output)
    {
        // T10 joined the assets (11 -> 12: ten mechanism rooms plus hub and reusable connector).
        check(R1InputValidation.Rooms(assets).Length == 12,
            "R1-M02 all twelve source resources validate", "ten mechanism rooms plus hub and reusable connector");
        TestDungeonAssets.Room group = R1InputValidation.Room(Path.Combine(assets, "GROUP.room.json"));
        check(group.anchors.Length == 1 && group.anchors[0].name == "center",
            "connector is not a party spawn", "GROUP needs its center, not artificial spawn pads");
        TestDungeonAssets.Room hub = R1InputValidation.Room(Path.Combine(assets, "HUB.room.json"));
        TestDungeonAssets.Room bad = Clone(hub);
        bad.anchors = new[] { new TestDungeonAssets.Anchor { name = "center", x = 13, y = 10 } };
        Reject(delegate { TestDungeonAssets.Validate(bad); }, "hub still requires four spawns", "missing spawn0");
        TestDungeonAssets.Room room = R1InputValidation.Room(Path.Combine(assets, "T01.room.json"));
        bad = Clone(room);
        bad.exits[0].x = 500;
        Reject(delegate { TestDungeonAssets.Validate(bad); }, "R1-M02 bad exit location", "exit");
        bad = Clone(room);
        bad.anchors[0].x = room.width;
        Reject(delegate { TestDungeonAssets.Validate(bad); }, "R1-M02 off-map anchor", "anchor");
        bad = Clone(room);
        bad.walls = new[] { new TestDungeonAssets.Rect {
            x = bad.anchors[0].x, y = bad.anchors[0].y, w = 2, h = 2 } };
        Reject(delegate { TestDungeonAssets.Validate(bad); }, "R1-M02 obstructed anchor", "anchor");
        bad = Clone(room);
        bad.enemies = new[] { new TestDungeonAssets.Enemy { guid = "not-a-guid", x = 3, y = 3 } };
        Reject(delegate { TestDungeonAssets.Validate(bad); }, "R1-M02 invalid enemy identity", "GUID");
        bad = Clone(room);
        bad.walls = new[] { new TestDungeonAssets.Rect { x = 10, y = 10, w = 2, h = 1 } };
        Reject(delegate { TestDungeonAssets.Validate(bad); }, "single-cell wall would be expanded by native integrity", "wall height");
        bad = Clone(group);
        bad.combat = true;
        Reject(delegate { TestDungeonAssets.Validate(bad); }, "combat connector rejected", "connector");
        string unknown = Path.Combine(output, "unknown-field.room.json");
        // Built from the real asset text, not from a serializer round trip: the round trip emits
        // `"pits":null` for a room that has no pits, and the validator rejects that null before it ever
        // reaches the unknown-field check (so this case used to red on the wrong contract).
        string unknownSource = File.ReadAllText(Path.Combine(assets, "T01.room.json")).TrimEnd();
        R1Evidence.WriteOnce(unknown, unknownSource.TrimEnd('}') + ",\"fallbackRoom\":\"empty\"}");
        Reject(delegate { R1InputValidation.Room(unknown); }, "R1-M02 no silent unknown-room field", "unknown field");
        string wrongType = Path.Combine(output, "wrong-type.room.json");
        Dictionary<string, object> values = Json.Deserialize<Dictionary<string, object>>(Json.Serialize(room));
        values["width"] = "24";
        R1Evidence.WriteOnce(wrongType, Json.Serialize(values));
        Reject(delegate { R1InputValidation.Room(wrongType); }, "room numeric types are strict", "width");

        string changed = Path.Combine(output, "changed-hash");
        Directory.CreateDirectory(changed);
        TestDungeonAssets.Manifest manifest = Json.Deserialize<TestDungeonAssets.Manifest>(
            File.ReadAllText(Path.Combine(assets, "rooms.manifest.json")));
        foreach (TestDungeonAssets.Asset entry in manifest.rooms)
            File.Copy(Path.Combine(assets, entry.file), Path.Combine(changed, entry.file));
        manifest.rooms[0].sha256 = new string('0', 64);
        Write(changed, "rooms.manifest.json", manifest);
        Reject(delegate { R1InputValidation.Rooms(changed); }, "R1-M02 wrong room hash", "SHA256 mismatch: GROUP");
        string escape = Path.Combine(output, "escape");
        Directory.CreateDirectory(escape);
        manifest.rooms[0].file = "../outside.room.json";
        Write(escape, "rooms.manifest.json", manifest);
        Reject(delegate { R1InputValidation.Rooms(escape); }, "room asset path traversal rejected", "escapes");

        R1WorkloadPlan workload = R1InputValidation.Workload(Path.Combine(assets, "workload.json"));
        check(workload.residentEnemies > 0 && workload.effectiveCombatSeconds <= workload.durationSeconds,
            "workload contract parses", workload.id);
        workload.effectiveCombatSeconds = workload.durationSeconds + 1;
        string invalidWorkload = Write(output, "invalid-workload.json", workload);
        Reject(delegate { R1InputValidation.Workload(invalidWorkload); }, "workload cannot claim excess useful time", "workload");
        int profiles = 0;
        foreach (string path in Directory.GetFiles(Path.Combine(assets, "faults"), "*.json"))
        {
            R1InputValidation.Fault(path);
            profiles++;
        }
        check(profiles >= 8, "all versioned fault profiles parse", profiles.ToString());
        string typo = Path.Combine(output, "fault-typo.json");
        R1Evidence.WriteOnce(typo, "{\"schemaVersion\":1,\"latencMs\":80}");
        Reject(delegate { R1InputValidation.Fault(typo); }, "fault typo cannot silently become clean network", "latencMs");
    }

    private static void CatalogTests(string output)
    {
        TestCaseCatalog.CaseEntry[] one = TestCaseCatalog.Select("T05", "T05-01", "groups", 4, true);
        check(one.Length == 1 && one[0].CaseId == "T05-01", "R1-M04 direct case selection", "T05/T05-01");
        TestCaseCatalog.CaseEntry[] subset = TestCaseCatalog.Select("T01,T05", "all", "groups", 4, false);
        bool exact = subset.Length > 1;
        foreach (TestCaseCatalog.CaseEntry entry in subset) exact &= entry.RoomId == "T01" || entry.RoomId == "T05";
        check(exact, "R1-M04 room subset selection", subset.Length.ToString());
        check(TestCaseCatalog.Select("all", "currency", "groups", 4, false).Length >= 2,
            "mechanism tag selection", "currency");
        check(TestCaseCatalog.Select("all", "facility", "probe", 1, true).Length == 0,
            "facility-only does not invent product cases", "zero");
        TestCaseCatalog.CaseEntry[] references = TestCaseCatalog.Select("all", "references", "groups", 4, true);
        bool referenceOnly = references.Length == 7 && references[references.Length - 1].CaseId == "HUB-02";
        foreach (TestCaseCatalog.CaseEntry entry in references) referenceOnly &= entry.Suite == "reference" && entry.Implemented;
        check(referenceOnly, "reference suite excludes feature drafts and exits last", references.Length.ToString()
            + " last=" + references[references.Length - 1].CaseId);
        check(TestCaseCatalog.Select("T05", "references", "groups", 4, true)[0].CaseId == "T05-02",
            "room subset can select only reference implementations", "T05-02");
        check(TestCaseCatalog.Select("T03", "baselines", "groups", 4, true)[0].CaseId == "T03-02",
            "product red baseline is a separate explicit suite", "T03-02");
        Reject(delegate { TestCaseCatalog.Select("all", "all", "groups", 4, true); },
            "all does not silently skip draft contracts", "NOT_IMPLEMENTED");
        Reject(delegate { TestCaseCatalog.Select("TYPO", "facility", "groups", 4, false); },
            "facility still validates RoomSet", "TYPO");
        Reject(delegate { TestCaseCatalog.Select("all", "probe", "probe", 4, true); },
            "obsolete ambiguous probe selector rejected", "probe");
        Reject(delegate { TestCaseCatalog.Select("all", "facility", "star", 4, true); },
            "obsolete star layout cannot silently become groups", "TestLayout");
        Reject(delegate { TestCaseCatalog.Select("T01,T01", "all", "groups", 4, false); },
            "duplicate room selector rejected", "duplicate");
        Reject(delegate { TestCaseCatalog.Select("T01", "T05-01", "groups", 4, false); },
            "empty intersection rejected", "empty");
        Reject(delegate { TestCaseCatalog.Select("all", "T05-01", "probe", 4, false); },
            "probe cannot masquerade as nine rooms", "Probe");
        Reject(delegate { TestCaseCatalog.Select("T05", "T05-01", "groups", 1, true); },
            "four-wallet case requires four roles", "four");
        // ---- `-CaseSet implemented` (ruling F.49 / ledger row 9) ----
        // The selector means RoomSet n implemented.  The two failure modes it must never have are
        // "runs a draft" (over-run) and "silently runs fewer cases than the intersection" (under-run),
        // so both the positive shape and every combination that would hide them are asserted here.
        TestCaseCatalog.CaseEntry[] implementedAll = TestCaseCatalog.Select("all", "implemented", "groups", 4, false);
        int implementedCount = 0, totalCount = 0;
        foreach (TestCaseCatalog.CaseEntry entry in TestCaseCatalog.All())
        {
            totalCount++;
            if (entry.Implemented) implementedCount++;
        }
        bool everyImplemented = implementedAll.Length == implementedCount && implementedAll.Length > 0;
        foreach (TestCaseCatalog.CaseEntry entry in implementedAll) everyImplemented &= entry.Implemented;
        check(everyImplemented, "case-set implemented selects exactly the implemented catalogue (no draft over-run)",
            implementedAll.Length + "/" + implementedCount + " of " + totalCount);
        check(implementedAll.Length < totalCount, "case-set implemented is a strict subset of the catalogue",
            totalCount.ToString());
        Reject(delegate { TestCaseCatalog.Select("all", "all", "groups", 4, true); },
            "case-set all still refuses to run the drafts (the gap implemented closes)", "NOT_IMPLEMENTED");
        TestCaseCatalog.CaseEntry[] implementedT10 = TestCaseCatalog.Select("T10", "implemented", "groups", 4, false);
        bool roomExact = implementedT10.Length > 0;
        foreach (TestCaseCatalog.CaseEntry entry in implementedT10) roomExact &= entry.RoomId == "T10" && entry.Implemented;
        check(roomExact, "case-set implemented intersects the requested room only (room subset honoured)",
            implementedT10.Length.ToString());
        string emptyRoom = null;
        System.Collections.Generic.Dictionary<string, int> perRoom = new System.Collections.Generic.Dictionary<string, int>();
        foreach (TestCaseCatalog.CaseEntry entry in TestCaseCatalog.All())
        {
            int seen;
            perRoom.TryGetValue(entry.RoomId, out seen);
            perRoom[entry.RoomId] = seen + (entry.Implemented ? 1 : 0);
        }
        foreach (System.Collections.Generic.KeyValuePair<string, int> room in perRoom)
            if (room.Value == 0) { emptyRoom = room.Key; break; }
        check(emptyRoom != null, "the catalogue still contains a draft-only room, so the empty intersection is reachable",
            emptyRoom == null ? "none" : emptyRoom);
        if (emptyRoom != null)
            Reject(delegate { TestCaseCatalog.Select(emptyRoom, "implemented", "groups", 4, false); },
                "implemented with a draft-only room is a named red, never an empty run", "IMPLEMENTED_EMPTY");
        Reject(delegate { TestCaseCatalog.Select("all", "implemented,T10-01", "groups", 4, false); },
            "case-set implemented cannot be mixed with case tokens (would silently narrow the set)", "implemented");
        Reject(delegate { TestCaseCatalog.Select("TYPO", "implemented", "groups", 4, false); },
            "case-set implemented still validates the RoomSet", "TYPO");
        TestCaseCatalog.CaseEntry missing = TestCaseCatalog.All().Find(delegate(TestCaseCatalog.CaseEntry c) { return !c.Implemented; });
        if (missing != null)
            Reject(delegate { TestCaseCatalog.Select("all", missing.CaseId, "groups", 4, true); },
                "unimplemented contract cannot pass the live gate", "NOT_IMPLEMENTED");
        string catalog = Path.Combine(output, "valid-cases.json");
        R1Evidence.WriteOnce(catalog, R1InputValidation.CatalogJson());
        R1InputValidation.ValidateCatalog(catalog);
        check(true, "R1-O04 compiled catalog round trip", TestCaseCatalog.Hash());
        R1InputValidation.CatalogDocument invalid = Json.Deserialize<R1InputValidation.CatalogDocument>(File.ReadAllText(catalog));
        invalid.cases[0].Actions = "skip native operation";
        string changed = Write(output, "changed-cases.json", invalid);
        Reject(delegate { R1InputValidation.ValidateCatalog(changed); }, "R1-O04 changed case contract rejected", "HUB-01");
        invalid.catalogHash = new string('0', 64);
        string badHash = Write(output, "wrong-catalog-hash.json", invalid);
        Reject(delegate { R1InputValidation.ValidateCatalog(badHash); }, "R1-O04 wrong catalog hash rejected", "hash");
    }

    private sealed class SyntheticActions
    {
        private System.Collections.IEnumerator Good() { yield break; }
        private void WrongReturn() { }
    }

    private static void AuthoringTests(string output)
    {
        List<TestCaseCatalog.CaseEntry> catalog = Json.Deserialize<List<TestCaseCatalog.CaseEntry>>(Json.Serialize(TestCaseCatalog.All()));
        List<TestCaseActions.Binding> bindings = TestCaseActions.All();
        List<string> sources = new List<string>();
        foreach (TestCaseActions.Binding binding in bindings) if (!sources.Contains(binding.SourceFile)) sources.Add(binding.SourceFile);
        TestCaseActions.Validate(catalog, bindings, sources);
        check(true, "authoring contracts/bindings/source list agree", catalog.Count + " contracts");
        List<TestCaseActions.Binding> missing = new List<TestCaseActions.Binding>(bindings);
        missing.RemoveAt(0);
        Reject(delegate { TestCaseActions.Validate(catalog, missing, sources); },
            "implemented case without action is rejected", "HUB-01");
        List<string> uncompiled = new List<string>(sources);
        uncompiled.Remove("TestDungeonCases.cs");
        Reject(delegate { TestCaseActions.Validate(catalog, bindings, uncompiled); },
            "uncompiled action source is rejected", "r1-fixture-sources.txt");
        missing.Add(bindings[1]);
        Reject(delegate { TestCaseActions.Validate(catalog, missing, sources); },
            "duplicate registration is rejected", "duplicate");
        catalog[0].ExpectedObservations = "";
        Reject(delegate { TestCaseActions.Validate(catalog, bindings, sources); },
            "missing expected native observation is rejected", "contract field");
        catalog[0].ExpectedObservations = "native door";
        catalog[0].Budgets.Execute = 0;
        Reject(delegate { TestCaseActions.Validate(catalog, bindings, sources); },
            "zero action deadline is rejected", "budget");
        catalog[0].Budgets.Execute = catalog[0].DeadlineSeconds;
        catalog[0].Suite = "draft";
        Reject(delegate { TestCaseActions.Validate(catalog, bindings, sources); },
            "draft cannot be labelled implemented", "draft/implemented");
        TestCaseActions.Binding sample = new TestCaseActions.Binding {
            CaseId = "T01-90", SourceFile = "Example.cs", Method = "Good" };
        check(sample.Resolve(typeof(SyntheticActions)).Name == "Good",
            "action signature binds without executing it", "IEnumerator()");
        sample.Method = "Missing";
        Reject(delegate { sample.Resolve(typeof(SyntheticActions)); }, "missing compiled method rejected", "compiled action");
        sample.Method = "WrongReturn";
        Reject(delegate { sample.Resolve(typeof(SyntheticActions)); }, "wrong action return type rejected", "IEnumerator");
    }

    private static void EvidenceTests(string output)
    {
        string evidence = Path.Combine(output, "immutable.txt");
        R1Evidence.WriteOnce(evidence, "original failure\n");
        Reject(delegate { R1Evidence.WriteOnce(evidence, "PASS"); }, "failed attempt cannot be overwritten", "already exists");
        check(File.ReadAllText(evidence) == "original failure\n" && !File.Exists(evidence + ".pending"),
            "evidence publication leaves original intact", "atomic and append-only");
        Reject(delegate { R1Scope.Key("..", "T01-01", 0, "move", "A"); }, "relative EventKey rejected", "relative");
        Reject(delegate { R1Scope.Key("run", "T01-01", -1, "move", "A"); }, "negative EventKey ordinal rejected", "ordinal");
    }

    private static string Request(string run, string stage, string command, bool enabled)
    {
        string path = Path.Combine(Path.Combine(run, "control"), stage.Replace('/', '_') + "-" + command + ".request");
        R1Evidence.WriteOnce(path, command + "\n" + stage + "\n" + enabled + "\n");
        return Path.ChangeExtension(path, ".response");
    }

    private static void Until(Func<bool> predicate, int timeout)
    {
        Stopwatch clock = Stopwatch.StartNew();
        while (!predicate() && clock.ElapsedMilliseconds < timeout) Thread.Sleep(2);
        if (!predicate()) throw new TimeoutException("Offline UDP/controller deadline");
    }

    private static void ControllerTests(string output)
    {
        Directory.CreateDirectory(output);
        using (UdpClient host = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
        using (UdpClient client = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
        {
            host.Client.ReceiveTimeout = client.Client.ReceiveTimeout = 3000;
            int hp = ((IPEndPoint)host.Client.LocalEndPoint).Port;
            int cp = ((IPEndPoint)client.Client.LocalEndPoint).Port;
            using (R1UdpFaultProxy proxy = new R1UdpFaultProxy("B", 0, 0, hp, cp, new R1FaultPlan(), 438270, output))
            using (R1FaultController controller = new R1FaultController(output, new[] { proxy }))
            {
                string stage = R1Scope.Key("offline", "T08-01", 1, "case", "all");
                string response = Request(output, stage, "arm", true);
                controller.Service();
                check(File.ReadAllText(response).StartsWith("OK\n" + stage + "\n", StringComparison.Ordinal),
                    "R1-O06 file control arms actual proxy", stage);
                IPEndPoint front = new IPEndPoint(IPAddress.Loopback, proxy.ListenPort);
                IPEndPoint remote = null;
                foreach (int duration in new[] { 500, 2000 })
                {
                    response = Request(output, stage, "outage-" + duration, true);
                    int before = proxy.Drops;
                    controller.Service();
                    Stopwatch clock = Stopwatch.StartNew();
                    byte[] packet = R1FixtureContractTests.Packet(1, (uint)duration, false);
                    client.Send(packet, packet.Length, front);
                    Until(delegate { return proxy.Drops > before; }, 1000);
                    check(File.ReadAllText(response).StartsWith("OK\n", StringComparison.Ordinal) && host.Available == 0,
                        "real UDP manual outage " + duration, "control ACK survives; gameplay is dropped");
                    while (clock.ElapsedMilliseconds <= duration + 20) Thread.Sleep(5);
                    client.Send(packet, packet.Length, front);
                    check(R1PacketFacts.Parse(host.Receive(ref remote)).transaction == (uint)duration,
                        "real UDP resumes after outage " + duration, "native gameplay datagram delivered");
                }
                response = Request(output, stage, "quiesce", false);
                controller.Service();
                check(!File.Exists(response), "quiesce is not acknowledged before observation", "next service verifies drain");
                Until(delegate { controller.Service(); return File.Exists(response); }, 3000);
                check(File.ReadAllText(response).StartsWith("OK\n", StringComparison.Ordinal) && proxy.Pending == 0,
                    "actual controller quiescence", "queue empty before ACK");
                response = Request(output, stage, "cancel", false);
                controller.Service();
                string next = R1Scope.Key("offline", "T08-01", 2, "case", "all");
                response = Request(output, next, "arm", true);
                controller.Service();
                check(File.ReadAllText(response).StartsWith("OK\n" + next, StringComparison.Ordinal),
                    "case reset permits a new namespace", next);
                response = Request(output, next, "cancel", false);
                controller.Service();
                check(proxy.Failure == "" && proxy.Pending == 0, "controller releases without leaked packets", proxy.Failure);
            }
        }
    }

    private static void InvalidControllerTests(string output)
    {
        Directory.CreateDirectory(output);
        using (R1FaultController controller = new R1FaultController(output, new R1UdpFaultProxy[0]))
        {
            string stage = R1Scope.Key("offline", "T06-03", 1, "case", "all");
            Request(output, stage, "arm", true);
            controller.Service();
            string wrong = R1Scope.Key("offline", "T06-03", 2, "case", "all");
            string response = Request(output, wrong, "cancel", false);
            Reject(controller.Service, "different case cannot cancel active faults", "different active case");
            check(File.ReadAllText(response).StartsWith("INVALID ", StringComparison.Ordinal),
                "fault controller cannot fabricate completion", wrong);
        }
    }
}
