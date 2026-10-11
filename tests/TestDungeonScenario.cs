using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Dungeonator;
using UnityEngine;

// R1 test dungeon scenario (plan 4.3/4.8/4.9): loads the fixture TestFloor,
// validates the facility against the manifest, then executes the selected
// cases.  `infraResult` (did the map/cases/oracle actually run?) and
// `productResult` (did the product satisfy the behaviour assertions?) are
// reported separately: R1 keeps product failures red while the facility has to
// be green (plan 4.6).
public sealed partial class FourPlayerScenario
{
    private const int TestDungeonSeed = 438270;
    private int setupTeleports;
    private int nativeDoorWalks;
    private int clearedRooms;
    private int descendedFloors;
    private string facilityResult = "unknown";
    private string layoutHash = "";
    private string roomSet = "all";
    private string caseSet = "facility";
    private string testLayout = "groups";
    // True on the one role the runner starts after the others are already in the floor: it joins
    // the host's session instead of opening a run of its own, so the generator/front-door steps
    // do not apply to it and are replaced by session-side checks.
    private bool lateFollower;

    private IEnumerator RunDungeonScenario()
    {
        string[] args = Environment.GetCommandLineArgs();
        roomSet = Argument(args, "-etgm-four-roomset");
        caseSet = Argument(args, "-etgm-four-caseset");
        testLayout = Argument(args, "-etgm-test-layout");
        if (string.IsNullOrEmpty(roomSet)) roomSet = "all";
        if (string.IsNullOrEmpty(caseSet)) caseSet = "facility";
        if (string.IsNullOrEmpty(testLayout)) testLayout = "groups";
        string roleCount = Argument(args, "-etgm-four-rolecount");
        int parsed;
        if (roleCount != null && int.TryParse(roleCount, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
            activeRoleCount = Mathf.Clamp(parsed, 1, 4);
        // R7.1 (plan 10.3): mechanism profiles that are still drafts may be *executed* to
        // collect their witness chain, but they never become a pass: every draft case is
        // reported as NOT_IMPLEMENTED and excluded from the implemented-case count.  Running
        // them is opt-in (-etgm-allow-draft), so the default entry keeps requiring implemented
        // contracts exactly as before.
        bool allowDraft = Argument(args, "-etgm-allow-draft") == "1";
        lateFollower = role == Argument(args, "-etgm-latejoin-role");
        ApplyRoleCharacters(Argument(args, "-etgm-role-characters"));
        TestCaseCatalog.CaseEntry[] selection =
            TestCaseCatalog.Select(roomSet, caseSet, testLayout, activeRoleCount, !allowDraft);
        InitCoordinator();
        string facilityCheck = Argument(args, "-etgm-facility-check");
        bool nativeControl = facilityCheck == "native-control";
        TestDungeonFactory.Layout = testLayout;
        TestDungeonAssets.DirectoryPath = Argument(args, "-etgm-test-assets");
        TestDungeonFactory.Enabled = Argument(args, "-etgm-test-flow") == "1";
        TestDungeonFactory.LoadFailureProbe = facilityCheck == "load-failure";
        TestDungeonFactory.Install();
        FaultScript.Configure(Argument(args, "-etgm-fault-script"),
            ParseInt(Argument(args, "-etgm-fault-seed"), 0), Path.Combine(directory, "delivery-" + role + ".tsv"));
        Log("DUNGEON start layout=" + testLayout + " roomSet=" + roomSet + " caseSet=" + caseSet
            + " roles=" + activeRoleCount + " fault=" + (FaultScript.Active ? string.Join("|", FaultScript.Rules) : "none"));

        yield return EnterTestFloor();
        if (failed)
        {
            facilityResult = "invalid";
            WriteDungeonResult(new TestObservationAdapter(mod));
            yield break;
        }
        if (nativeControl)
        {
            bool injected = false;
            foreach (RoomHandler room in GameManager.Instance.Dungeon.data.rooms)
            {
                string name = room == null ? "" : (room.GetRoomName() ?? "");
                injected |= name.StartsWith("T0", StringComparison.Ordinal)
                    || name.StartsWith("etgm_test_", StringComparison.Ordinal);
            }
            Check(!TestDungeonFactory.Enabled && !TestDungeonFactory.DidReplaceFlow()
                && TestDungeonFactory.OwnedResourceSnapshot().Length == 0 && !injected,
                "R1-M06 no test-flow flag: native first floor contains no fixture rooms/resources");
            layoutHash = "native-control";
            facilityResult = failed ? "invalid" : "valid";
            WriteOnce(Path.Combine(directory, "native-control.txt"), "flowFlag=absent\nownedResources="
                + TestDungeonFactory.OwnedResourceSnapshot().Length + "\ninjected=" + injected
                + "\nnativeRooms=" + GameManager.Instance.Dungeon.data.rooms.Count + "\n");
            WriteDungeonResult(new TestObservationAdapter(mod));
            Mark("dungeon-complete");
            yield break;
        }

        Dictionary<string, RoomHandler> rooms = TestDungeonFactory.MapGeneratedRooms();
        List<TestDungeonFactory.TestRoomSpec> specs = TestDungeonFactory.CurrentSpecs();
        string hash;
        List<string> problems = TestRoomManifest.Validate(rooms, specs, out hash);
        layoutHash = hash;
        TestRoomManifest.WriteManifest(Path.Combine(directory, "room-manifest.tsv"), rooms, specs, hash,
            ScenarioOracle.NetworkFloor(), GameManager.Instance.Dungeon.tileIndices.tilesetId.ToString());
        TestCaseCatalog.WriteCatalog(Path.Combine(directory, "case-catalog.tsv"));
        WeaponCoverageManifest.WriteManifest(Path.Combine(directory, "weapon-manifest.tsv"));
        TestObservationAdapter adapter = new TestObservationAdapter(mod);
        adapter.WriteProbe(Path.Combine(directory, "adapter-probe.tsv"));
        List<string> missing = adapter.MissingRequired();
        foreach (string name in missing)
            problems.Add("product diagnostic field '" + name + "' is missing: fixture and product DLL do not match");
        Log("DUNGEON adapter " + adapter.Describe());

        bool replaced = TestDungeonFactory.DidReplaceFlow();
        if (!replaced && !lateFollower) problems.Add("the test flow was never assigned by the generator (last="
            + TestDungeonFactory.LastResult + ")");
        // The late joiner never runs the generator: it receives the host's already-built floor, so
        // the claim here is that the synced rooms are the test rooms, not that it replaced a flow.
        Check(replaced || lateFollower, "the fixture test flow replaced the native floor layout"
            + (lateFollower ? " (late joiner: the host built the shared floor)" : ""));
        Check(rooms.ContainsKey(TestDungeonFactory.HubRoomName),
            "the hub room from the test flow exists in the generated dungeon");
        int found = 0;
        foreach (TestDungeonFactory.TestRoomSpec spec in specs)
            if (rooms.ContainsKey(spec.Id)) found++;
        Check(found == specs.Count, "all " + specs.Count + " test rooms loaded (found=" + found + ")");
        foreach (string problem in problems) Log("DUNGEON-INVALID " + problem);
        facilityResult = problems.Count == 0 ? "valid" : "invalid";
        Check(problems.Count == 0, "the test dungeon manifest matches the generated dungeon");
        if (failed)
        {
            // A facility failure is decisive for the infra result: no case can
            // produce trustworthy evidence on a map that did not load as
            // designed.  The run still writes its result and exits.
            WriteDungeonResult(adapter);
            Mark("dungeon-facility-failed");
            yield break;
        }

        if (selection.Length == 0)
        {
            WriteDungeonResult(adapter);
            Mark("dungeon-complete");
            yield break;
        }
        PrepareDungeonCases();
        Dictionary<string, CaseAction> registry = BuildDungeonCaseRegistry();
        List<string> executedCases = new List<string>();
        List<string> notRunCases = new List<string>();
        List<string> draftCases = new List<string>();
        foreach (TestCaseCatalog.CaseEntry entry in selection)
        {
            if (!entry.Implemented || !registry.ContainsKey(entry.CaseId))
            {
                if (allowDraft && registry.ContainsKey(entry.CaseId))
                {
                    // Executed for its witness evidence only: the case stays "not implemented"
                    // in the result, so the run cannot present it as coverage.
                    draftCases.Add(entry.CaseId);
                    Log("DUNGEON draft case executed for witness evidence (never a pass): " + entry.CaseId);
                    continue;
                }
                notRunCases.Add(entry.CaseId);
                Check(false, "selected case is NOT_IMPLEMENTED: " + entry.CaseId);
            }
        }
        Check(selection.Length > 0, "case selection resolves at least one implemented case");
        if (failed)
        {
            WriteDungeonResult(adapter);
            yield break;
        }
        foreach (TestCaseCatalog.CaseEntry entry in selection)
        {
            string caseId = entry.CaseId;
            yield return RunCoordinatedCase(entry, registry[caseId]);
            executedCases.Add(caseId);
            if (failed)
            {
                Log("DUNGEON invalid case or cleanup; stopping this floor without hiding the failed attempt");
                break;
            }
            Mark("dungeon-case-" + caseId);
        }
        foreach (TestCaseCatalog.CaseEntry entry in selection)
            if (!executedCases.Contains(entry.CaseId) && !notRunCases.Contains(entry.CaseId)
                && !draftCases.Contains(entry.CaseId)) notRunCases.Add(entry.CaseId);
        Log("DUNGEON cases executed=" + string.Join(",", executedCases.ToArray())
            + " notRun=" + (notRunCases.Count == 0 ? "none" : string.Join(",", notRunCases.ToArray()))
            + " draft=" + (draftCases.Count == 0 ? "none" : string.Join(",", draftCases.ToArray())));

        MergeCaseTraces();
        WriteDungeonResult(adapter);
        Mark("dungeon-complete");
    }

    // The party enters exactly like the foyer scenario: native front door, one
    // coordinated first floor.  The test flow only replaces the room graph of
    // that floor.
    private IEnumerator EnterTestFloor()
    {
        yield return WaitFor("dungeon main menu", delegate
        {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            return menu != null && GameManager.Instance != null && !GameManager.Instance.IsLoadingLevel
                && (bool)typeof(MainMenuFoyerController).GetField("Initialized", Hidden).GetValue(menu);
        }, 60f);
        if (failed) yield break;
        if (Argument(Environment.GetCommandLineArgs(), "-etgm-facility-check") == "startup-timeout")
        {
            Log("EXPECTED-NEGATIVE startup-timeout: responsive menu waits for runner's five-second deadline");
            yield return YieldUnscaled(120f);
            yield break;
        }
        Screen.SetResolution(960, 540, false);
        MainMenuFoyerController mainMenu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        typeof(MainMenuFoyerController).GetMethod("NewGameInternal", Hidden).Invoke(mainMenu, null);
        yield return WaitFor("dungeon character selector", delegate
        {
            return Foyer.Instance != null && Foyer.Instance.CurrentSelectedCharacterFlag != null;
        }, 20f);
        if (failed) yield break;
        FoyerCharacterSelectFlag chosen = null;
        foreach (FoyerCharacterSelectFlag flag in UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>())
            if (flag.CharacterPrefabPath == Characters[Array.IndexOf(Roles, role)]
                && !flag.IsAlternateCostume && flag.CanBeSelected()) { chosen = flag; break; }
        Check(chosen != null, "dungeon character can be selected");
        if (failed) yield break;
        Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, chosen));
        yield return WaitFor("dungeon native player", delegate
        {
            return GameManager.Instance.PrimaryPlayer != null && !GameManager.Instance.PrimaryPlayer.IsInputOverridden;
        }, 20f);
        if (failed) yield break;
        Mark("selected");
        yield return WaitFor("dungeon character selections", delegate { return AllMarked("selected"); }, 150f);
        if (failed) yield break;
        yield return WaitFor("dungeon connected roster", delegate { return RosterReady(); }, 30f);
        if (failed) yield break;

        // A late joiner selects its character in the foyer like everyone else, but the run it ends
        // up in is the one the host already opened: there is no native front door of its own to
        // walk through, and the floor it has to reach arrives over the session instead.
        bool follower = lateFollower;
        FoyerGungeonDoor door = null;
        if (follower)
        {
            yield return WaitFor("the late joiner is in the running session with a native player", delegate
            {
                return GameManager.Instance.PrimaryPlayer != null && Field<uint>("sessionEpoch") != 0;
            }, 90f);
            if (failed) yield break;
        }
        else
        {
            yield return WaitFor("dungeon front door registered", delegate
            {
                door = Field<FoyerGungeonDoor>("foyerPartyDoor");
                return door != null && door.specRigidbody != null;
            }, 10f);
            if (failed) yield break;
        }
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        Mark("dungeon-start-ready");
        yield return WaitFor("all native start baselines locked", delegate { return AllMarked("dungeon-start-ready"); }, 30f);
        if (role == "A")
        {
            int seed = ParseInt(Argument(Environment.GetCommandLineArgs(), "-etgm-test-seed"), TestDungeonSeed);
            GameManager.Instance.InitializeForRunWithSeed(seed);
            Invoke("OnSessionStartPressed");
        }
        float nextDiag = 0f;
        yield return WaitFor("bounded first-floor load completed or reported an error", delegate
        {
            if (TestDungeonFactory.Enabled && Time.realtimeSinceStartup > nextDiag)
            {
                nextDiag = Time.realtimeSinceStartup + 5f;
                Log("DUNGEON-WAIT " + DescribeWorld() + " layout=" + TestDungeonFactory.LastResult
                    + " failsRegen=" + LoopDungeonGenerator.NUM_FAILS_COMPOSITE_REGENERATION
                    + " failsAttach=" + LoopDungeonGenerator.NUM_FAILS_COMPOSITE_ATTACHMENT
                    + " gens=" + TestDungeonFactory.Generations);
            }
            return TestDungeonFactory.LastResult.StartsWith("invalid", StringComparison.Ordinal)
                || RoutesFloorReady(1, GlobalDungeonData.ValidTilesets.CASTLEGEON);
        }, follower ? 120f : 30f);
        Check(!TestDungeonFactory.LastResult.StartsWith("invalid", StringComparison.Ordinal),
            "bounded native generation: " + TestDungeonFactory.LastResult
                + " attempts=" + TestDungeonFactory.GenerationAttempts);
        if (failed) yield break;
        Check(RoutesFloorReady(1, GlobalDungeonData.ValidTilesets.CASTLEGEON),
            "dungeon native first floor through the existing session start");
        player = GameManager.Instance.PrimaryPlayer;
        player.SetInputOverride("etgm-four-test-case");
        Check(TestDungeonFactory.LastResult != null, "the generator recorded its flow decision");
        Log("DUNGEON floor1 ready layout=" + TestDungeonFactory.LastResult);
        yield return YieldUnscaled(1.5f);
    }

    private bool RosterReady()
    {
        // A late-join run reaches the floor with three players connected while the fourth process
        // is started later, so the early roles expect one fewer peer than the late role, which by
        // then has all four on the wire.
        string late = Argument(Environment.GetCommandLineArgs(), "-etgm-latejoin-role");
        int expected = activeRoleCount - 1;
        if (!string.IsNullOrEmpty(late) && role != late) expected = activeRoleCount - 2;
        if (expected < 0) expected = 0;
        if (Map("remotePlayers").Count != expected) return false;
        return Map("ghosts").Count == expected;
    }

    private static int ParseInt(string text, int fallback)
    {
        int value;
        if (text != null && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            return value;
        return fallback;
    }

    private void CountSetupTeleport()
    {
        setupTeleports++;
    }

    private void WriteDungeonResult(TestObservationAdapter adapter)
    {
        string path = Path.Combine(directory, "dungeon-" + role + ".tsv");
        List<string> lines = new List<string>();
        lines.Add("role\tslot\tfloor\tlayoutHash\trooms\tfacility\tadapterMissing\t"
            + "setupTeleports\tnativeDoorWalks\tclearedRooms\tdescendedFlows\tproductChecks\tproductFailures\t"
            + "slowPrepare\tslowObserve");
        int roomCount = GameManager.Instance != null && GameManager.Instance.Dungeon != null
            && GameManager.Instance.Dungeon.data != null ? GameManager.Instance.Dungeon.data.rooms.Count : -1;
        lines.Add(role + "\t" + ScenarioOracle.Slot() + "\t" + ScenarioOracle.NetworkFloor() + "\t"
            + layoutHash + "\t" + roomCount + "\t" + facilityResult + "\t"
            + (adapter != null ? adapter.MissingRequired().Count : -1) + "\t"
            + setupTeleports + "\t" + nativeDoorWalks + "\t" + clearedRooms + "\t" + descendedFloors + "\t"
            + productChecks + "\t" + productFailures + "\t"
            + slowPrepareRole + "\t" + slowObserveRole);
        WriteOnce(path, string.Join("\n", lines.ToArray()) + "\n");
        Log("DUNGEON-RESULT role=" + role + " facility=" + facilityResult + " layoutHash=" + layoutHash
            + " rooms=" + roomCount + " setupTeleports=" + setupTeleports + " nativeDoorWalks=" + nativeDoorWalks
            + " clearedRooms=" + clearedRooms + " descended=" + descendedFloors
            + " productChecks=" + productChecks + " productFailures=" + productFailures);
    }
}
