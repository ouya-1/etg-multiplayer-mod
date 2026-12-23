// lane #297-a1 tests-only fixture: room enemy snapshot / rewind / respawn (implemented on the
// #236-a1 skeleton that is already tracked in main). NOT product code: no src/, no wire change,
// no deployment. It never raises player health and never touches shared fixtures.
// Self-written; only vanilla game APIs and this repository's own fixture shapes are used. No code,
// binary or resource from ETG-Gameplay-Dashboard (GPL-3.0-only) is copied or loaded.
//
// Receipt/snapshot shape: tests/RoomSnapshotReceipt.cs (shared DTO v1, owned by lane #297-a1; #298
// reads it only). Contract: docs/current/issue297-fixture-v1-contract-20261024.md.
// Hard rules: cameraView=room, productAcceptance=false, uncovered[] mandatory, inputRestored="NA".
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using BepInEx;
using BepInEx.Bootstrap;
using Dungeonator;
using EtgMultiplayer.Tests;
using UnityEngine;

[Serializable]
public sealed class RoomSnapshotInputIdentity
{
    public string launchId;
    public string candidateSha256;
    public string deployedSha256;
    public string fixtureSha256;
}

// lane #297-a2: written by -etgm-snapshot-sanity only. A lightweight ready marker (not a product
// receipt) that lets the runner prove the fixture really ran inside the isolated tree.
[Serializable]
public sealed class RoomSnapshotSanityMarker
{
    public int schema;
    public string kind;
    public int issue;
    public string status;
    public string suiteRunId;
    public int pid;
    public string role;
    public string mode;
    public string root;
    public string output;
    public string bepInExRoot;
    public string fixtureSha256;
    public string candidateSha256;
    public string deployedSha256;
    public string[] argv;
    public int frame;
    public bool gameManagerReady;
    public string utc;
}

[BepInPlugin("com.local.etg.roomsnapshotfixture", "Room Snapshot Fixture", "1.0.0")]
public sealed class RoomSnapshotFixture : BaseUnityPlugin
{
    private const string OwnedMarker = "generation-probe-owned.txt";
    // #297-a3 gob3e4: the foyer gate starts the run asynchronously. The fixture reuses the #298
    // FLOOR-TRANSITION form (docs/current/fixture-floor-transition-reusable-20261024.md): it never
    // starts a level itself, it waits >=300 s per stage with 5 s diagnostics and fails with a
    // classified status instead of consuming the runner's whole 600 s window.
    private const float FoyerWaitSeconds = 300f;
    private const string StatusObserved = "SNAPSHOT_OBSERVED";

    private string root, output, role, mode, action, actionsCsv, roleMode, skipPath, error;
    private string identityPath, identityLaunchId, sanityRunId;
    private int repeat = 3, midPhase = 2, observeFrames = 30;
    private float seconds = 8f;
    private bool active, finished, nativeUnityExecution, identityInvalid, sanityMode, sanityQuit;
    private int sanityFrames;
    private readonly List<string> snapshotRoles = new List<string>();
    private int snapshotSeed = 297297;
    private object modInstance;
    private bool lobbyReadyWritten;
    // #297-a3 two-process orchestration state. The runner starts B as soon as A reports a bound
    // UDP port, so the fixture publishes its own state instead of making the runner guess from
    // log tails. Every field here is a value, not a verdict (the verdicts stay in the receipts).
    private string sessionStatusPath, sessionState = "armed", sessionFailure;
    private readonly List<string> stageHistory = new List<string>();
    // gob3e5 checkpoint: how long the current stage has been silent (no AddStage). The runner prints
    // it in every diag line so a stalled floor transition is visible mid-window, not only at the end.
    private float lastStageRealtime;
    private readonly List<string> criteriaRows = new List<string>();
    private int statusWrites, statusReads;
    private bool statusRoundtripOk = true;
    private string statusRoundtripDetail = "";
    private float nextStatusWriteAt, nextDiagLogAt;
    private bool writeReadInvalid;
    private readonly List<string> writeReadRows = new List<string>();
    private int listeningPort;
    private bool reflectedHosting, reflectedClient, reflectedSessionStarted, reflectedListening;
    private int reflectedPeers, reflectedMask, reflectedMembers, reflectedSlot;
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private int stage;
    private string status = "STARTING", suiteStatus = "STARTING";
    private string suiteRunId, currentCaseId = "none", currentAction = "none";
    private int currentRepeatIndex = -1;
    private string currentCaseStatus = StatusObserved, currentCaseError;
    private string[] argv;
    private int issue;
    private string fixtureSha256, identityCandidateSha256, identityDeployedSha256;
    private string launchStartUtcString;
    private RoomHandler trackedRoom;
    private readonly List<string> actionList = new List<string>();
    private readonly List<SnapshotRefV1> snapshots = new List<SnapshotRefV1>();
    private readonly List<SnapshotDiffV1> diffs = new List<SnapshotDiffV1>();
    private readonly List<NegativeControlV1> negativeControls = new List<NegativeControlV1>();
    private readonly List<string> uncovered = new List<string>();
    private readonly List<string> suiteUncovered = new List<string>();
    private readonly List<SuiteCaseV1> suiteCases = new List<SuiteCaseV1>();
    private readonly Dictionary<int, int> spawnFrames = new Dictionary<int, int>();
    private readonly Dictionary<int, int> firstSeenFrames = new Dictionary<int, int>();
    private int windowStartFrame, windowEndFrame, caseWindowStartFrame;
    private float launchStartedRealtime, suiteStartedRealtime;
    private int observationDrops;

    private void Awake()
    {
        argv = Environment.GetCommandLineArgs();
        root = Arg("-etgm-snapshot-root");
        role = Arg("-etgm-tag");
        mode = Arg("-etgm-snapshot-mode");
        action = Arg("-etgm-snapshot-action");
        actionsCsv = Arg("-etgm-snapshot-actions");
        roleMode = Arg("-etgm-snapshot-role-mode");
        skipPath = Arg("-etgm-snapshot-skip");
        identityPath = Arg("-etgm-snapshot-identity");
        sanityRunId = Arg("-etgm-snapshot-sanity");
        string rolesCsv = Arg("-etgm-snapshot-roles");
        if (String.IsNullOrEmpty(rolesCsv)) rolesCsv = "A,B";
        foreach (string item in rolesCsv.Split(new char[] { ',' }))
        {
            string value = item.Trim();
            if (value.Length > 0 && !snapshotRoles.Contains(value)) snapshotRoles.Add(value);
        }
        snapshotSeed = ArgInt("-etgm-snapshot-seed", 297297);
        repeat = Math.Max(1, ArgInt("-etgm-snapshot-repeat", 3));
        midPhase = Math.Max(0, ArgInt("-etgm-snapshot-mid-phase", 2));
        seconds = Math.Max(1f, ArgFloat("-etgm-snapshot-seconds", 8f));
        observeFrames = Math.Max(1, ArgInt("-etgm-snapshot-observe-frames", 30));
        if (String.IsNullOrEmpty(skipPath)) skipPath = "off";
        if (String.IsNullOrEmpty(roleMode)) roleMode = "actor";
        if (String.IsNullOrEmpty(actionsCsv) && !String.IsNullOrEmpty(action)) actionsCsv = action;
        bool argsOk = !String.IsNullOrEmpty(root) && (role == "A" || role == "B")
            && (mode == "room" || mode == "boss")
            && (roleMode == "actor" || roleMode == "observer")
            && BuildActionList(actionsCsv);
        if (!argsOk)
        {
            enabled = false;
            return;
        }
        root = Path.GetFullPath(root);
        output = Path.GetFullPath(Path.Combine(Paths.BepInExRootPath, ".."));
        if (!String.Equals(output, Path.Combine(root, role), StringComparison.OrdinalIgnoreCase)
            || !File.Exists(Path.Combine(output, OwnedMarker)))
        {
            throw new InvalidOperationException("Room snapshot fixture requires its own runtime tree.");
        }
        issue = mode == "boss" ? 298 : 297;
        if (mode == "room")
        {
            for (int i = 0; i < actionList.Count; i++)
            {
                if (actionList[i] == "intro")
                {
                    enabled = false;
                    return;
                }
            }
        }
        if (roleMode == "observer")
        {
            for (int i = 0; i < actionList.Count; i++)
            {
                if (actionList[i] != "snapshot")
                {
                    enabled = false;
                    return;
                }
            }
        }
        fixtureSha256 = Sha256File(Path.Combine(Path.Combine(Paths.BepInExRootPath, "plugins"), "EtgRoomSnapshotFixture.dll"));
        LoadIdentity();
        if (!String.IsNullOrEmpty(sanityRunId))
        {
            // -SanityLaunch: the tree guard above already ran (BepInEx root/.. == root/role and the
            // owned marker exists). Write the ready marker, never run the case pipeline and never
            // write a product receipt; Update() quits gracefully as soon as the game is up.
            sanityMode = true;
            suiteRunId = sanityRunId;
            launchStartUtcString = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            nativeUnityExecution = true;
            WriteSanityMarker("ARMED");
            return;
        }
        if (!IsSha256(identityCandidateSha256)) identityInvalid = true;
        suiteRunId = DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff", CultureInfo.InvariantCulture) + "-" + role;
        launchStartUtcString = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        launchStartedRealtime = Time.realtimeSinceStartup;
        nativeUnityExecution = true;
        active = true;
        // #297-a3: every mainline real-play fixture skips the boot intro cutscene before the foyer
        // menu can initialize (tests/RealPlayProbe.cs:165, tests/FourPlayerScenario.cs:147,
        // tests/GenerationProbe.cs:32). Without it the menu only appears after
        // FinalIntroSequenceManager finishes, and the #297-a2 window proved that gate can stay
        // closed for a whole window (player.log: "Doing startup foyer checks!" then no main menu
        // for 90 s while the foyer scene itself was up).
        Foyer.DoIntroSequence = false;
        // Two instances run at once: an unfocused window must keep ticking or the peer barrier and
        // the roster handshake stall until the other side times out.
        Application.runInBackground = true;
        sessionStatusPath = Path.Combine(output, "session-status-" + role + ".json");
        listeningPort = ArgInt("-etgm-listen", 0);
        AddStage("armed pid=" + Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture)
            + " listen=" + listeningPort.ToString(CultureInfo.InvariantCulture));
        WriteSessionStatus(true);
        Logger.LogInfo("room-snapshot fixture armed role=" + role + " mode=" + mode + " actions=" + actionsCsv
            + " repeat=" + repeat.ToString(CultureInfo.InvariantCulture) + " roleMode=" + roleMode
            + " introSkipped=true runInBackground=true listen=" + listeningPort.ToString(CultureInfo.InvariantCulture));
    }

    private bool BuildActionList(string csv)
    {
        actionList.Clear();
        if (String.IsNullOrEmpty(csv)) return false;
        string[] parts = csv.Split(new char[] { ',' });
        for (int i = 0; i < parts.Length; i++)
        {
            string value = parts[i].Trim().ToLowerInvariant();
            if (value == "snapshot" || value == "rewind" || value == "respawn" || value == "intro")
            {
                if (!actionList.Contains(value)) actionList.Add(value);
            }
            else
            {
                return false;
            }
        }
        return actionList.Count > 0;
    }

    private void LoadIdentity()
    {
        identityCandidateSha256 = null;
        identityDeployedSha256 = null;
        try
        {
            string plugin = Path.Combine(Path.Combine(Paths.BepInExRootPath, "plugins"), "EtgMultiplayerMod.dll");
            if (File.Exists(plugin)) identityCandidateSha256 = Sha256File(plugin);
        }
        catch (Exception) { }
        if (!String.IsNullOrEmpty(identityPath) && File.Exists(identityPath))
        {
            try
            {
                RoomSnapshotInputIdentity identity = JsonUtility.FromJson<RoomSnapshotInputIdentity>(File.ReadAllText(identityPath));
                if (identity != null)
                {
                    if (!String.IsNullOrEmpty(identity.candidateSha256)) identityCandidateSha256 = identity.candidateSha256;
                    identityDeployedSha256 = identity.deployedSha256;
                    identityLaunchId = identity.launchId;
                    if (!String.IsNullOrEmpty(identity.fixtureSha256)) fixtureSha256 = identity.fixtureSha256;
                }
            }
            catch (Exception readError)
            {
                Logger.LogWarning("room-snapshot identity read failed: " + readError.Message);
            }
        }
        if (String.IsNullOrEmpty(identityDeployedSha256)) identityDeployedSha256 = null;
    }

    private void Update()
    {
        if (sanityMode)
        {
            if (sanityQuit) return;
            sanityFrames++;
            if (sanityFrames > 180 || GameManager.Instance != null)
            {
                sanityQuit = true;
                WriteSanityMarker("READY_QUIT");
                Application.Quit();
            }
            return;
        }
        if (!active || finished) return;
        if (stage == 0)
        {
            // #297-a2: the suite coroutine starts at boot and waits for the native main menu itself
            // (EnterSharedRun). The old gate (GameManager+PrimaryPlayer) never held out of the
            // lobby and, worse, would have begun the case pipeline inside the foyer.
            stage = 1;
            StartCoroutine(Run());
        }
        // #297-a3: publish the two-process state on a fixed cadence (the runner reads it every 5 s
        // and prints one diagnostic line per side). Writing from Update keeps it alive while the
        // suite coroutine waits inside the foyer for the peer.
        TickSessionStatus();
    }

    private IEnumerator Run()
    {
        suiteStartedRealtime = Time.realtimeSinceStartup;
        if (identityInvalid)
        {
            FinishSuite("INVALID(identity)", "candidate sha256 missing or unreadable");
            yield break;
        }
        // Ready handshake and case execution are decoupled (#297-a2): EnterSharedRun writes the
        // lobby ready marker (so the runner launches B) and only returns after the shared run has
        // actually started; the case pipeline below still waits for a real combat room.
        yield return StartCoroutine(EnterSharedRun());
        if (finished) yield break;
        // #298 form stage 2: floor ready (departure was waited for inside EnterSharedRun). Reading
        // CurrentRoom at the instant IsFoyer flips false is the gob3e4 race.
        yield return StartCoroutine(Wait("floor ready", FloorReady, FoyerWaitSeconds));
        if (finished) yield break;
        trackedRoom = GameManager.Instance.PrimaryPlayer.CurrentRoom;
        if (trackedRoom == null)
        {
            FinishSuite("INVALID(no-room)", "floor ready reported no room " + DiagnosticFields());
            yield break;
        }
        if (!ModeMatchesRoom())
        {
            FinishSuite("INVALID(mode-room-mismatch)", "mode=" + mode + " category=" + RoomCategory());
            yield break;
        }
        // The floor intro spawns the starting room's enemies a few seconds after floor ready, and
        // teleporting the player during that intro NREs inside PlayerController.HandleTeleport
        // (gob3e5: AttemptTeleportToRoom -> NullReferenceException -> the coroutine chain died).
        // Give the starting room its own window first; only then move, and only with WarpToPoint.
        if (mode == "room" && ActiveEnemyCount() == 0)
        {
            yield return StartCoroutine(Wait("starting room enemies", StartingRoomEnemies, 90f));
            if (finished) yield break;
        }
        if (mode == "room" && ActiveEnemyCount() == 0)
        {
            bool sought = false;
            yield return StartCoroutine(SeekCombatRoom(delegate(bool ok) { sought = ok; }));
            if (!sought)
            {
                FinishSuite("INVALID(no-combat-room)", "no combat room with active enemies reachable from "
                    + trackedRoom.GetRoomName() + " " + DiagnosticFields());
                yield break;
            }
            uncovered.Add("ROOM_SEEK_TELEPORT:" + trackedRoom.GetRoomName());
        }
        // gob3e5: the state must advance once the waits are done, otherwise the diag line keeps
        // showing the last wait while the case pipeline runs (contradiction the runner could not explain).
        SetState("combat");
        AddStage("combat-ready room=" + RoomNameSafe() + " enemies=" + ActiveEnemyCount().ToString(CultureInfo.InvariantCulture));
        WritePendingCriteria("pending: combat room ready, cases not started");
        windowStartFrame = Time.frameCount;
        WriteReadyMarker("combat");
        if (actionList.Count == 1 && actionList[0] == "intro")
        {
            currentAction = "intro";
            currentCaseId = "intro-r0";
            BeginCase();
            RoomSnapshotV1 introSnap = Capture("intro");
            yield return StartCoroutine(ObserveIntro(introSnap));
            AddSnapshot("intro", introSnap);
            WriteCaseReceipt();
        }
        else
        {
            for (int a = 0; a < actionList.Count; a++)
            {
                currentAction = actionList[a];
                for (int i = 0; i < repeat; i++)
                {
                    currentCaseId = currentAction + "-r" + i.ToString(CultureInfo.InvariantCulture);
                    currentRepeatIndex = i;
                    BeginCase();
                    caseWindowStartFrame = Time.frameCount;
                    yield return StartCoroutine(RunOneCase(currentAction));
                    WriteCaseReceipt();
                    if (currentCaseStatus != StatusObserved)
                    {
                        FinishSuite(currentCaseStatus, currentCaseError);
                        yield break;
                    }
                }
            }
        }
        // #297-a2: do not quit before the peer has finished its own cases. A is the host; if it
        // quit first, the session would tear down under B's remaining cases (the probe runners
        // use the same per-role barriers for this reason). The barrier only waits for a peer
        // marker file inside the shared -etgm-snapshot-root; it changes no case criterion.
        windowEndFrame = Time.frameCount;
        if (snapshotRoles.Count > 1)
        {
            string peerRole = role == "A" ? "B" : "A";
            string peerMarker = Path.Combine(Path.Combine(root, peerRole), "fixture-cases-done-" + peerRole + ".txt");
            WriteCasesDoneMarker();
            float barrierDeadline = Time.realtimeSinceStartup + 120f;
            while (!File.Exists(peerMarker) && Time.realtimeSinceStartup < barrierDeadline) yield return null;
            if (!File.Exists(peerMarker)) suiteUncovered.Add("UNCOVERED(peer-barrier-timeout)");
        }
        FinishSuite(StatusObserved, null);
    }

    private void WriteCasesDoneMarker()
    {
        try
        {
            File.WriteAllText(Path.Combine(output, "fixture-cases-done-" + role + ".txt"), suiteRunId,
                new UTF8Encoding(false));
        }
        catch (Exception) { }
    }

    private IEnumerator RunOneCase(string actionName)
    {
        RoomSnapshotV1 baseline = Capture("baseline");
        AddSnapshot("baseline", baseline);
        if (actionName == "snapshot" || roleMode == "observer")
        {
            yield return null;
            RunNegativeControls(baseline);
            yield break;
        }
        if (actionName == "rewind")
        {
            bool left = false;
            yield return StartCoroutine(LeaveRoom(delegate(bool ok) { left = ok; }));
            if (!left)
            {
                SetInvalid("INVALID(no-exit)", "could not leave room for vanilla reset");
                yield break;
            }
            string resetError = null;
            try
            {
                trackedRoom.ResetPredefinedRoomLikeDarkSouls();
            }
            catch (Exception exception)
            {
                resetError = exception.GetType().Name;
            }
            if (resetError != null)
            {
                SetInvalid("INVALID(reset-exception:" + resetError + ")", "ResetPredefinedRoomLikeDarkSouls threw");
                yield break;
            }
            yield return null;
            yield return null;
            bool returned = false;
            yield return StartCoroutine(EnterRoom(trackedRoom, delegate(bool ok) { returned = ok; }));
            if (!returned)
            {
                SetInvalid("INVALID(no-reentry)", "could not re-enter room after vanilla reset");
                yield break;
            }
            if (ActiveEnemyCount() == 0)
            {
                uncovered.Add("UNCOVERED(reset-gated)");
            }
        }
        else if (actionName == "respawn")
        {
            yield return StartCoroutine(ClearActiveEnemies());
            yield return StartCoroutine(RespawnFromSnapshot(baseline));
            yield return null;
            RoomSnapshotV1 entered = Capture("after-respawn-enter");
            AddSnapshot("after-respawn-enter", entered);
            for (int f = 0; f < observeFrames; f++) yield return null;
        }
        RoomSnapshotV1 after = Capture("after-" + actionName);
        AddSnapshot("after-" + actionName, after);
        Diff(baseline, after);
        if (actionName == "rewind") EvaluateRewindCriteria(baseline, after);
        RunNegativeControls(baseline);
    }

    private int ActiveEnemyCount()
    {
        try
        {
            List<AIActor> enemies = trackedRoom.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            return enemies == null ? 0 : enemies.Count;
        }
        catch (Exception) { return 0; }
    }

    private void BeginCase()
    {
        snapshots.Clear();
        diffs.Clear();
        negativeControls.Clear();
        uncovered.Clear();
        spawnFrames.Clear();
        firstSeenFrames.Clear();
        currentCaseStatus = StatusObserved;
        currentCaseError = null;
        observationDrops = 0;
    }

    private void SetInvalid(string invalidStatus, string reason)
    {
        currentCaseStatus = invalidStatus;
        currentCaseError = reason;
    }

    private void WriteReadyMarker(string stageTag)
    {
        try
        {
            Directory.CreateDirectory(output);
            int processId = 0;
            try { processId = Process.GetCurrentProcess().Id; }
            catch (Exception) { }
            File.WriteAllText(Path.Combine(output, "fixture-ready-" + role + ".txt"),
                suiteRunId + "|" + processId.ToString(CultureInfo.InvariantCulture) + "|" + role + "|"
                + stageTag + "|" + Time.frameCount.ToString(CultureInfo.InvariantCulture),
                new UTF8Encoding(false));
        }
        catch (Exception readyError)
        {
            Logger.LogWarning("room-snapshot ready marker failed: " + readyError.Message);
        }
    }

    // #297-a2 product-path fix. The mod's own foyer gate intercepts the native party door
    // (src/EtgMultiplayerFoyerGate.cs:34-44) and only starts the shared run once every lobby
    // member has assembled at it (:87-111 EvaluateFoyerGate/ExitGateSatisfied; player.log:82
    // logs the same rule). A single process therefore parks in the foyer forever, and a fixture
    // that only waited for GameManager+PrimaryPlayer would either never write ready (runner
    // never launches B) or start its case pipeline inside the foyer. This coroutine drives the
    // same native menu/character-select/door sequence the other real-play fixtures use
    // (tests/FourPlayerFoyerScenario.cs:119-136, tests/RealPlayProbe.cs:1566-1607). Ready is
    // written as soon as the foyer player exists ("lobby"), which is what lets the runner launch
    // B; the case pipeline still only starts after !IsFoyer and still requires a real combat
    // room. Nothing here fabricates a receipt or relaxes a case criterion.
    private IEnumerator EnterSharedRun()
    {
        // #297-a3 two-process orchestration. The fixture owns no deadline here: the runner has a
        // single window deadline (-TimeoutSeconds, >=300 s) and prints one diagnostic line every
        // 5 s from session-status-<role>.json. #297-a2 died on a fixture-side 90 s deadline; a
        // shorter deadline inside the fixture is exactly the failure mode the hard gate forbids.
        bool newGameRequested = false;
        while (true)
        {
            if (!RefreshReflectedState()) yield break;
            if (CharacterSelectOpen())
            {
                SetState("select");
                break;
            }
            if (!newGameRequested && MainMenuReady())
            {
                MethodInfo newGame = typeof(MainMenuFoyerController).GetMethod("NewGameInternal", Hidden);
                if (newGame == null)
                {
                    FailFoyer("INVALID(foyer:new-game-hook)", "MainMenuFoyerController.NewGameInternal not found");
                    yield break;
                }
                MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
                if (menu == null)
                {
                    // The menu compacted between the predicate and the call; retry next frame.
                    yield return null;
                    continue;
                }
                newGameRequested = true;
                newGame.Invoke(menu, null);
                AddStage("new-game-invoked menuFound=true initialized=true");
                Logger.LogInfo("room-snapshot foyer: native NewGameInternal invoked (role=" + role + ")");
            }
            else if (!newGameRequested)
            {
                SetState("boot");
            }
            yield return null;
        }
        FoyerCharacterSelectFlag chosen = FindSelectableCharacter();
        if (chosen == null)
        {
            FailFoyer("INVALID(foyer:character-select)", "no selectable native character for role " + role);
            yield break;
        }
        Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, chosen));
        AddStage("character-selected path=" + chosen.CharacterPrefabPath);
        while (GameManager.Instance == null || GameManager.Instance.PrimaryPlayer == null
            || GameManager.Instance.PrimaryPlayer.IsInputOverridden)
        {
            if (GameManager.Instance == null && GameManager.HasInstance == false)
            {
                // GameManager can be mid-swap while the foyer scene loads; keep waiting, but keep
                // the state file current so the runner's diagnostic line shows it.
                SetState("player");
            }
            if (!RefreshReflectedState()) yield break;
            yield return null;
        }
        SetState("player");
        if (!lobbyReadyWritten)
        {
            lobbyReadyWritten = true;
            WriteReadyMarker("lobby");
            // #297-a3 gob3e4: a role that is killed before its suite finishes must still leave an
            // honest criteria artifact behind (count=0 + reason), instead of nothing at all.
            WritePendingCriteria();
            AddStage("lobby-ready pid=" + Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture));
            Logger.LogInfo("room-snapshot ready written at lobby (role=" + role
                + "); the case pipeline waits for the shared run and a combat room");
        }
        int memberMask = (1 << snapshotRoles.Count) - 1;
        AddStage("roster-wait mask=" + memberMask.ToString(CultureInfo.InvariantCulture));
        SetState("roster");
        while (!RosterReady(memberMask))
        {
            if (!RefreshReflectedState()) yield break;
            yield return null;
        }
        AddStage("roster-ready mask=" + memberMask.ToString(CultureInfo.InvariantCulture));
        if (role == "A") GameManager.Instance.InitializeForRunWithSeed(snapshotSeed);
        SetState("departing");
        AddStage("host-seeded seed=" + snapshotSeed.ToString(CultureInfo.InvariantCulture) + " role=" + role);
        yield return WaitFoyerDeparture();
        if (finished) yield break;
        AddStage("shared-run-started isFoyer=false");
        WritePendingCriteria("pending: shared run started, waiting for floor ready");
        Logger.LogInfo("room-snapshot wait foyer departure satisfied isFoyer=false");
    }

    // ---- #298 FLOOR-TRANSITION form, reused verbatim in shape --------------------------------
    // Order (docs/current/fixture-floor-transition-reusable-20261024.md): main party door already
    // resolved by the mod -> lobby mask == members -> the mod gate itself calls RequestLobbyStart,
    // the fixture only waits for the departure / floor ready results. No self-started level, no
    // invented stage names, and every wait is >=300 s with a 5 s diagnostic line.

    private IEnumerator WaitFoyerDeparture()
    {
        float start = Time.realtimeSinceStartup;
        float nextWarpAt = 0f;
        float nextLog = 0f;
        while (true)
        {
            GameManager manager = GameManager.Instance;
            if (manager != null && !manager.IsFoyer && !manager.IsLoadingLevel)
            {
                Logger.LogInfo("room-snapshot wait foyer departure satisfied after " + Secs(start) + "s isFoyer=false");
                yield break;
            }
            if (Time.realtimeSinceStartup - start > FoyerWaitSeconds)
            {
                // Same classified shape as #298's reusable form: values ride inside the status.
                FailFoyer("INVALID(foyer:departure-timeout:" + DiagCompact() + ")",
                    "wait=foyer departure waited=" + Secs(start) + "s");
                yield break;
            }
            // Assembly is what makes the mod gate fire (src/EtgMultiplayerFoyerGate.cs:87-111 measures
            // every lobby member against FoyerAssemblyPoint): keep the player on the party door.
            if (Time.realtimeSinceStartup >= nextWarpAt)
            {
                nextWarpAt = Time.realtimeSinceStartup + 2f;
                WarpToPartyDoor();
            }
            if (Time.realtimeSinceStartup >= nextLog)
            {
                nextLog = Time.realtimeSinceStartup + 5f;
                Logger.LogInfo("room-snapshot wait foyer departure " + Secs(start) + "s " + DiagnosticFields());
            }
            SetState("departing");
            if (!RefreshReflectedState()) yield break;
            yield return null;
        }
    }

    private bool StartingRoomEnemies()
    {
        return ActiveEnemyCount() > 0;
    }

    private bool FloorReady()
    {
        GameManager manager = GameManager.Instance;
        return manager != null && !manager.IsFoyer && !manager.IsLoadingLevel
            && manager.PrimaryPlayer != null && manager.PrimaryPlayer.CurrentRoom != null
            && manager.Dungeon != null && manager.Dungeon.data != null
            && manager.Dungeon.data.rooms != null && manager.Dungeon.data.rooms.Count > 0;
    }

    private IEnumerator Wait(string label, Func<bool> predicate, float timeoutSeconds)
    {
        float start = Time.realtimeSinceStartup;
        float nextLog = 0f;
        while (true)
        {
            if (predicate())
            {
                Logger.LogInfo("room-snapshot wait " + label + " satisfied after " + Secs(start) + "s");
                yield break;
            }
            if (Time.realtimeSinceStartup - start > timeoutSeconds)
            {
                string kind = String.Equals(label, "foyer departure", StringComparison.Ordinal)
                    ? "foyer:departure-timeout"
                    : (String.Equals(label, "floor ready", StringComparison.Ordinal)
                        ? "fixture:floor-transition-timeout:party=departure;bEntered=false"
                        : "fixture:wait-" + label.Replace(' ', '-') + "-timeout");
                FailFoyer("INVALID(" + kind + "," + DiagCompact() + ")", "wait=" + label + " waited=" + Secs(start) + "s");
                yield break;
            }
            if (Time.realtimeSinceStartup >= nextLog)
            {
                nextLog = Time.realtimeSinceStartup + 5f;
                Logger.LogInfo("room-snapshot wait " + label + " " + Secs(start) + "s " + DiagnosticFields());
            }
            SetState("wait:" + label);
            if (!RefreshReflectedState()) yield break;
            yield return null;
        }
    }

    private static string Secs(float start)
    {
        return ((int)(Time.realtimeSinceStartup - start)).ToString(CultureInfo.InvariantCulture);
    }

    // Failure statuses carry their values (#298 form uses commas inside the INVALID(...) payload).
    private string DiagCompact()
    {
        return DiagnosticFields().Replace(' ', ',');
    }

    private string RoomNameSafe()
    {
        try
        {
            if (GameManager.HasInstance && GameManager.Instance != null && GameManager.Instance.PrimaryPlayer != null
                && GameManager.Instance.PrimaryPlayer.CurrentRoom != null)
                return GameManager.Instance.PrimaryPlayer.CurrentRoom.GetRoomName();
        }
        catch (Exception) { }
        return "-";
    }

    private void FailFoyer(string invalidStatus, string reason)
    {
        sessionState = "invalid:" + invalidStatus;
        sessionFailure = reason;
        AddStage("fail " + invalidStatus + " " + reason);
        WriteSessionStatus(true);
        FinishSuite(invalidStatus, reason);
    }

    private bool MainMenuReady()
    {
        if (!GameManager.HasInstance || GameManager.Instance.IsLoadingLevel) return false;
        MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        return menu != null && MainMenuInitialized(menu);
    }

    private static bool CharacterSelectOpen()
    {
        try { return Foyer.Instance != null && Foyer.Instance.CurrentSelectedCharacterFlag != null; }
        catch (Exception) { return false; }
    }

    private static bool MainMenuInitialized(MainMenuFoyerController menu)
    {
        try
        {
            FieldInfo field = typeof(MainMenuFoyerController).GetField("Initialized", Hidden);
            return field != null && Convert.ToBoolean(field.GetValue(menu), CultureInfo.InvariantCulture);
        }
        catch (Exception) { return false; }
    }

    private FoyerCharacterSelectFlag FindSelectableCharacter()
    {
        string[] preferred = new string[] { "PlayerRogue", "PlayerMarine", "PlayerConvict", "PlayerGuide" };
        int index = snapshotRoles.IndexOf(role);
        string wanted = preferred[Mathf.Clamp(index, 0, preferred.Length - 1)];
        FoyerCharacterSelectFlag fallback = null;
        foreach (FoyerCharacterSelectFlag flag in UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>())
        {
            if (flag == null || flag.IsAlternateCostume || !flag.CanBeSelected()) continue;
            if (flag.CharacterPrefabPath == wanted) return flag;
            if (fallback == null) fallback = flag;
        }
        return fallback;
    }

    private static object FindModPluginInstance()
    {
        try
        {
            foreach (KeyValuePair<string, PluginInfo> pair in Chainloader.PluginInfos)
            {
                if (pair.Value == null || pair.Value.Metadata == null) continue;
                if (pair.Value.Metadata.GUID == "com.local.etg.multiplayer") return pair.Value.Instance;
            }
        }
        catch (Exception) { }
        return null;
    }

    private object ModField(string name)
    {
        if (modInstance == null) modInstance = FindModPluginInstance();
        if (modInstance == null) return null;
        try
        {
            FieldInfo field = modInstance.GetType().GetField(name, Hidden);
            return field == null ? null : field.GetValue(modInstance);
        }
        catch (Exception) { return null; }
    }

    // Unlike optional diagnostics, a missing slot or phase must not look like the host or a stopped session.
    private T SessionValue<T>(string name)
    {
        if (modInstance == null) modInstance = FindModPluginInstance();
        if (modInstance == null) throw new InvalidOperationException("Session plugin unavailable");
        Type type = modInstance.GetType();
        FieldInfo field = type.GetField(name, Hidden);
        if (field != null) return (T)field.GetValue(modInstance);
        PropertyInfo property = type.GetProperty(name, Hidden);
        if (property == null || !property.CanRead) throw new MissingMemberException(type.FullName, name);
        return (T)property.GetValue(modInstance, null);
    }

    // IsClient remains a separate diagnostic, not the inverse of hosting.
    private object ModMember(string name)
    {
        object value = ModField(name);
        if (value != null) return value;
        if (modInstance == null) modInstance = FindModPluginInstance();
        if (modInstance == null) return null;
        try
        {
            PropertyInfo property = modInstance.GetType().GetProperty(name, Hidden);
            return property == null ? null : property.GetValue(modInstance, null);
        }
        catch (Exception) { return null; }
    }

    private bool RosterReady(int memberMask)
    {
        object foyerMask = ModField("lobbyFoyerMask");
        object members = ModField("lobbyMembers");
        if (foyerMask == null || members == null) return false;
        try
        {
            return Convert.ToInt32(foyerMask, CultureInfo.InvariantCulture) == memberMask
                && Convert.ToInt32(members, CultureInfo.InvariantCulture) == memberMask;
        }
        catch (Exception) { return false; }
    }

    private void WarpToPartyDoor()
    {
        FoyerGungeonDoor door = ModField("foyerPartyDoor") as FoyerGungeonDoor;
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (door == null || door.specRigidbody == null || player == null) return;
        int slot = SessionValue<byte>("mySlot");
        // Same assembly point the product gate itself measures from
        // (src/EtgMultiplayerFoyerGate.cs:46-50 FoyerAssemblyPoint = door centre + down * 1.5) and
        // the same lateral spread the probe uses (tests/RealPlayProbe.cs:1633-1634), so two players
        // do not overlap into one collider.
        Vector2 point = door.specRigidbody.UnitCenter + Vector2.down * 1.5f
            + new Vector2((slot % 2) - 0.5f, -(slot / 2)) + Vector2.right * (slot * 0.6f);
        try { player.WarpToPoint(point, false, true); }
        catch (Exception) { }
    }

    /// <summary>
    /// Reflects the mod's own session fields every tick and republishes them in
    /// session-status-&lt;role&gt;.json. Read-only: the fixture never writes a product field.
    /// </summary>
    private bool RefreshReflectedState()
    {
        try
        {
            bool hosting = SessionValue<bool>("hosting");
            bool started = SessionValue<bool>("sessionStarted");
            byte slot = SessionValue<byte>("mySlot");
            object client = ModMember("IsClient");
            object peers = ModField("peers");
            object mask = ModField("lobbyFoyerMask");
            object members = ModField("lobbyMembers");
            object link = ModField("link");
            object port = ModField("boundPort");
            reflectedHosting = hosting;
            reflectedClient = client != null && Convert.ToBoolean(client, CultureInfo.InvariantCulture);
            reflectedSessionStarted = started;
            reflectedPeers = CounterValue(peers);
            reflectedMask = CounterValue(mask);
            reflectedMembers = CounterValue(members);
            reflectedSlot = slot;
            string linkText = link == null ? "" : Convert.ToString(link, CultureInfo.InvariantCulture);
            int bound = CounterValue(port);
            if (bound > 0) listeningPort = bound;
            // "listening" is the anchor the runner uses to launch B: the host session is open and its
            // UDP port is bound (link=Listening, or a concrete boundPort). It must never be inferred
            // from the lobby state, which is exactly the a2 coupling that cost a whole window.
            reflectedListening = reflectedHosting && !reflectedClient
                && (linkText.IndexOf("Listening", StringComparison.OrdinalIgnoreCase) >= 0 || bound > 0);
            return true;
        }
        catch (Exception error)
        {
            FailFoyer("INVALID(fixture:session-reflection)", error.ToString());
            return false;
        }
    }

    private static int CounterValue(object value)
    {
        if (value == null) return -1;
        try
        {
            // C#5 (Unity 2017.4): no pattern matching; cast instead.
            System.Collections.ICollection collection = value as System.Collections.ICollection;
            if (collection != null) return collection.Count;
            return Convert.ToInt32(value, CultureInfo.InvariantCulture);
        }
        catch (Exception) { return -1; }
    }

    private void AddStage(string detail)
    {
        if (stageHistory.Count >= 64) stageHistory.RemoveAt(0);
        stageHistory.Add(DateTime.UtcNow.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) + "|" + detail);
        lastStageRealtime = Time.realtimeSinceStartup;
    }

    private void SetState(string value)
    {
        if (String.Equals(sessionState, value, StringComparison.Ordinal)) return;
        sessionState = value;
        AddStage("state=" + value);
    }

    private void TickSessionStatus()
    {
        if (String.IsNullOrEmpty(sessionStatusPath)) return;
        if (Time.realtimeSinceStartup < nextStatusWriteAt) return;
        nextStatusWriteAt = Time.realtimeSinceStartup + 2f;
        if (!RefreshReflectedState()) return;
        WriteSessionStatus(false);
        if (Time.realtimeSinceStartup >= nextDiagLogAt)
        {
            nextDiagLogAt = Time.realtimeSinceStartup + 5f;
            Logger.LogInfo("room-snapshot diag role=" + role + " " + DiagnosticFields());
        }
    }

    private string DiagnosticFields()
    {
        return "stage=" + sessionState
            + " menuFound=" + BoolText(UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>() != null)
            + " hasGameManager=" + BoolText(GameManager.HasInstance)
            + " isLoading=" + BoolText(GameManager.HasInstance && GameManager.Instance.IsLoadingLevel)
            + " initialized=" + BoolText(MenuInitializedSafe())
            + " foyerMask=" + reflectedMask.ToString(CultureInfo.InvariantCulture)
            + " roster=" + reflectedMembers.ToString(CultureInfo.InvariantCulture)
            + " hosting=" + BoolText(reflectedHosting)
            + " peers=" + reflectedPeers.ToString(CultureInfo.InvariantCulture)
            + " isClient=" + BoolText(reflectedClient)
            + " mySlot=" + reflectedSlot.ToString(CultureInfo.InvariantCulture)
            + " sessionStarted=" + BoolText(reflectedSessionStarted)
            + " listening=" + BoolText(reflectedListening)
            + " listen=" + listeningPort.ToString(CultureInfo.InvariantCulture)
            + " isFoyer=" + BoolText(GameManager.HasInstance && GameManager.Instance.IsFoyer)
            + " hasRoom=" + BoolText(GameManager.HasInstance && GameManager.Instance.PrimaryPlayer != null
                && GameManager.Instance.PrimaryPlayer.CurrentRoom != null)
            + " roomName=" + RoomNameSafe()
            + " charSelect=" + BoolText(CharacterSelectOpen())
            + " doIntroSequence=" + BoolText(Foyer.DoIntroSequence)
            + " doMainMenu=" + BoolText(Foyer.DoMainMenu)
            + " lastStageAge=" + ((int)(Time.realtimeSinceStartup - lastStageRealtime)).ToString(CultureInfo.InvariantCulture)
            + " history=" + stageHistory.Count.ToString(CultureInfo.InvariantCulture);
    }

    private static bool MenuInitializedSafe()
    {
        MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        return menu != null && MainMenuInitialized(menu);
    }

    private static string BoolText(bool value)
    {
        return value ? "True" : "False";
    }

    // JSON literals are lowercase; BoolText is for human/log/console fields only.
    private static string JsonBool(bool value)
    {
        return value ? "true" : "false";
    }

    // ---- managed JSON writer (#297-a3 hard gate 7) -------------------------------------------
    // Unity's JsonUtility silently drops List<T> on both directions in this engine build (FI-001),
    // so every list-bearing artifact this lane adds is written by this hand-rolled writer and then
    // read back: writeCount/readCount are compared and an empty readback is INVALID(fixture:empty-list),
    // never a silent pass. The v1 receipts keep their contract shape (JsonUtility) but the same
    // readback check runs over each list they contain.
    private static string JsonStr(string value)
    {
        if (value == null) return "null";
        StringBuilder text = new StringBuilder(value.Length + 2);
        text.Append('"');
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            switch (c)
            {
                case '"': text.Append("\\\""); break;
                case '\\': text.Append("\\\\"); break;
                case '\n': text.Append("\\n"); break;
                case '\r': text.Append("\\r"); break;
                case '\t': text.Append("\\t"); break;
                default:
                    if (c < 32) text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else text.Append(c);
                    break;
            }
        }
        text.Append('"');
        return text.ToString();
    }

    private static void JsonField(StringBuilder text, string name, string rawValue, bool comma)
    {
        text.Append("  \"").Append(name).Append("\": ").Append(rawValue);
        if (comma) text.Append(',');
        text.Append('\n');
    }

    private static string ReadTextShared(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (StreamReader reader = new StreamReader(stream))
            {
                return reader.ReadToEnd();
            }
        }
        catch (Exception) { return null; }
    }

    private static int CountToken(string text, string token)
    {
        if (String.IsNullOrEmpty(text) || String.IsNullOrEmpty(token)) return 0;
        int count = 0, at = 0;
        while (true)
        {
            int found = text.IndexOf(token, at, StringComparison.Ordinal);
            if (found < 0) break;
            count++;
            at = found + token.Length;
        }
        return count;
    }

    private void WriteSessionStatus(bool force)
    {
        if (String.IsNullOrEmpty(sessionStatusPath)) return;
        try
        {
            Directory.CreateDirectory(output);
            StringBuilder history = new StringBuilder();
            for (int i = 0; i < stageHistory.Count; i++)
            {
                if (i > 0) history.Append(',');
                history.Append("{\"seq\":").Append(i.ToString(CultureInfo.InvariantCulture))
                    .Append(",\"line\":").Append(JsonStr(stageHistory[i])).Append('}');
            }
            StringBuilder body = new StringBuilder();
            body.Append("{\n");
            JsonField(body, "schema", "1", true);
            JsonField(body, "kind", JsonStr("room-snapshot-session-status"), true);
            JsonField(body, "issue", issue.ToString(CultureInfo.InvariantCulture), true);
            JsonField(body, "lane", JsonStr("297-a3"), true);
            JsonField(body, "role", JsonStr(role), true);
            JsonField(body, "mode", JsonStr(mode), true);
            JsonField(body, "pid", Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture), true);
            JsonField(body, "utc", JsonStr(DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)), true);
            JsonField(body, "frame", Time.frameCount.ToString(CultureInfo.InvariantCulture), true);
            JsonField(body, "suiteRunId", JsonStr(suiteRunId), true);
            JsonField(body, "state", JsonStr(sessionState), true);
            JsonField(body, "lastStageAgeSeconds", ((int)(Time.realtimeSinceStartup - lastStageRealtime)).ToString(CultureInfo.InvariantCulture), true);
            JsonField(body, "failure", JsonStr(sessionFailure == null ? "" : sessionFailure), true);
            JsonField(body, "stage", JsonStr(sessionState), true);
            // JSON literals are lowercase (a "True" here would make the runner's
            // ConvertFrom-Json fail and B would never be launched).
            JsonField(body, "menuFound", JsonBool(UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>() != null), true);
            JsonField(body, "hasGameManager", JsonBool(GameManager.HasInstance), true);
            JsonField(body, "isLoading", JsonBool(GameManager.HasInstance && GameManager.Instance.IsLoadingLevel), true);
            JsonField(body, "initialized", JsonBool(MenuInitializedSafe()), true);
            JsonField(body, "foyerMask", reflectedMask.ToString(CultureInfo.InvariantCulture), true);
            JsonField(body, "roster", reflectedMembers.ToString(CultureInfo.InvariantCulture), true);
            JsonField(body, "hosting", JsonBool(reflectedHosting), true);
            JsonField(body, "peers", reflectedPeers.ToString(CultureInfo.InvariantCulture), true);
            JsonField(body, "isClient", JsonBool(reflectedClient), true);
            JsonField(body, "mySlot", reflectedSlot.ToString(CultureInfo.InvariantCulture), true);
            JsonField(body, "sessionStarted", JsonBool(reflectedSessionStarted), true);
            JsonField(body, "listening", JsonBool(reflectedListening), true);
            JsonField(body, "listenPort", listeningPort.ToString(CultureInfo.InvariantCulture), true);
            JsonField(body, "isFoyer", JsonBool(GameManager.HasInstance && GameManager.Instance.IsFoyer), true);
            JsonField(body, "hasRoom", JsonBool(GameManager.HasInstance && GameManager.Instance.PrimaryPlayer != null
                && GameManager.Instance.PrimaryPlayer.CurrentRoom != null), true);
            JsonField(body, "roomName", JsonStr(RoomNameSafe()), true);
            JsonField(body, "charSelect", JsonBool(CharacterSelectOpen()), true);
            JsonField(body, "doIntroSequence", JsonBool(Foyer.DoIntroSequence), true);
            JsonField(body, "doMainMenu", JsonBool(Foyer.DoMainMenu), true);
            JsonField(body, "primaryPlayer", JsonBool(GameManager.HasInstance && GameManager.Instance.PrimaryPlayer != null), true);
            JsonField(body, "partyDoor", JsonBool(ModField("foyerPartyDoor") != null), true);
            JsonField(body, "historyWriteCount", "-1", true);
            JsonField(body, "historyReadCount", "-1", true);
            JsonField(body, "roundtripOk", "false", true);
            JsonField(body, "history", "[" + history.ToString() + "]", false);
            body.Append("}\n");
            File.WriteAllText(sessionStatusPath, body.ToString(), new UTF8Encoding(false));
            string readBack = ReadTextShared(sessionStatusPath);
            int writeCount = stageHistory.Count;
            int readCount = CountToken(readBack, "\"seq\":");
            statusWrites++;
            statusReads = readCount;
            statusRoundtripOk = readCount == writeCount && (writeCount == 0 || readCount > 0);
            statusRoundtripDetail = "history writeCount=" + writeCount.ToString(CultureInfo.InvariantCulture)
                + " readCount=" + readCount.ToString(CultureInfo.InvariantCulture)
                + " ok=" + BoolText(statusRoundtripOk);
            if (!statusRoundtripOk)
            {
                writeReadInvalid = true;
                writeReadRows.Add("session-status-" + role + ".json|history|" + writeCount.ToString(CultureInfo.InvariantCulture)
                    + "|" + readCount.ToString(CultureInfo.InvariantCulture) + "|false");
                Logger.LogError("room-snapshot session status roundtrip failed: " + statusRoundtripDetail);
            }
            // Fill the measured counts into the same file (second write of the same content plus
            // counts), so the runner can print write/read instead of a verdict it cannot see.
            string finalized = readBack
                .Replace("  \"historyWriteCount\": -1", "  \"historyWriteCount\": " + writeCount.ToString(CultureInfo.InvariantCulture))
                .Replace("  \"historyReadCount\": -1", "  \"historyReadCount\": " + readCount.ToString(CultureInfo.InvariantCulture))
                .Replace("  \"roundtripOk\": false", "  \"roundtripOk\": " + (statusRoundtripOk ? "true" : "false"));
            if (!String.Equals(finalized, readBack, StringComparison.Ordinal))
            {
                File.WriteAllText(sessionStatusPath, finalized, new UTF8Encoding(false));
            }
            if (force) Logger.LogInfo("room-snapshot session status written " + statusRoundtripDetail + " state=" + sessionState);
        }
        catch (Exception statusError)
        {
            Logger.LogWarning("room-snapshot session status write failed: " + statusError.Message);
        }
    }

    private void AppendCriterion(string id, int repeatIndex, bool passed, string expected, string observed, string reason)
    {
        StringBuilder row = new StringBuilder();
        row.Append("{\"id\":").Append(JsonStr(id))
            .Append(",\"repeatIndex\":").Append(repeatIndex.ToString(CultureInfo.InvariantCulture))
            .Append(",\"passed\":").Append(passed ? "true" : "false")
            .Append(",\"expected\":").Append(JsonStr(expected))
            .Append(",\"observed\":").Append(JsonStr(observed))
            .Append(",\"reason\":").Append(JsonStr(reason))
            .Append('}');
        criteriaRows.Add(row.ToString());
        Logger.LogInfo("room-snapshot criterion id=" + id + " repeat=" + repeatIndex.ToString(CultureInfo.InvariantCulture)
            + " passed=" + BoolText(passed) + " expected=" + expected + " observed=" + observed + " reason=" + reason);
    }

    // #297-a3 product-window criteria. Three rows, each evaluated from its own evidence and never
    // short-circuited by the others: (1) the room intro/enemy layer came back after the vanilla
    // reset, (2) every sampled decoration row came back equal, (3) every rewind diff row is equal.
    private void EvaluateRewindCriteria(RoomSnapshotV1 baseline, RoomSnapshotV1 after)
    {
        string baseGuid = baseline == null || baseline.room == null ? null : baseline.room.guid;
        string afterGuid = after == null || after.room == null ? null : after.room.guid;
        int baseEnemies = baseline == null || baseline.enemies == null ? 0 : baseline.enemies.Count;
        int afterEnemies = after == null || after.enemies == null ? 0 : after.enemies.Count;
        bool sameRoom = !String.IsNullOrEmpty(baseGuid) && String.Equals(baseGuid, afterGuid, StringComparison.Ordinal);
        bool current = after != null && after.room != null && after.room.visibilityCurrent;
        bool advanced = baseline != null && after != null && baseline.entry != null && after.entry != null
            && after.entry.frame > baseline.entry.frame;
        bool introOk = sameRoom && current && advanced && afterEnemies > 0;
        AppendCriterion("intro-restored", currentRepeatIndex, introOk,
            "same room guid, visibilityCurrent=true, entry.frame advanced, enemies>0",
            "baselineGuid=" + (baseGuid == null ? "null" : baseGuid) + " afterGuid=" + (afterGuid == null ? "null" : afterGuid)
                + " visibilityCurrent=" + BoolText(current) + " entryFrame="
                + (after != null && after.entry != null ? after.entry.frame.ToString(CultureInfo.InvariantCulture) : "null")
                + " baselineEntryFrame=" + (baseline != null && baseline.entry != null ? baseline.entry.frame.ToString(CultureInfo.InvariantCulture) : "null")
                + " baselineEnemies=" + baseEnemies.ToString(CultureInfo.InvariantCulture)
                + " afterEnemies=" + afterEnemies.ToString(CultureInfo.InvariantCulture),
            introOk ? "native reset + re-entry restored the room's intro/enemy layer"
                : (afterEnemies == 0 ? "UNCOVERED(no-enemies-after-rewind)" : "room/intro state did not return after the vanilla reset"));
        int decorTotal = 0, decorEqual = 0, total = 0, equal = 0;
        for (int i = 0; i < diffs.Count; i++)
        {
            if (diffs[i] == null) continue;
            total++;
            if (diffs[i].equal) equal++;
            if (diffs[i].item != null && diffs[i].item.StartsWith("decor[", StringComparison.Ordinal))
            {
                decorTotal++;
                if (diffs[i].equal) decorEqual++;
            }
        }
        bool decorOk = decorTotal > 0 && decorEqual == decorTotal;
        AppendCriterion("decorations-restored", currentRepeatIndex, decorOk,
            "every decor[] diff equal (kind+position<=1, present/visible/broken/materialState)",
            "decorDiffs=" + decorTotal.ToString(CultureInfo.InvariantCulture)
                + " equal=" + decorEqual.ToString(CultureInfo.InvariantCulture),
            decorOk ? "all sampled decoration rows came back equal"
                : (decorTotal == 0 ? "UNCOVERED(no-decorations-sampled)" : "decoration rows did not come back equal after the vanilla reset"));
        bool allOk = total > 0 && equal == total;
        AppendCriterion("rewind-diff", currentRepeatIndex, allOk,
            "every diff row equal (room/enemy/decor)",
            "diffRows=" + total.ToString(CultureInfo.InvariantCulture)
                + " equal=" + equal.ToString(CultureInfo.InvariantCulture),
            allOk ? "baseline vs after-rewind equal on every sampled row"
                : (total == 0 ? "UNCOVERED(no-diff-rows)" : "rewind unequal on "
                    + (total - equal).ToString(CultureInfo.InvariantCulture) + " row(s)"));
    }

    private void AddWriteReadRow(string artifact, string field, int writeCount, int readCount, bool ok)
    {
        writeReadRows.Add(artifact + "|" + field + "|" + writeCount.ToString(CultureInfo.InvariantCulture)
            + "|" + readCount.ToString(CultureInfo.InvariantCulture) + "|" + BoolText(ok));
        if (!ok)
        {
            writeReadInvalid = true;
            string reason = writeCount > 0 && readCount == 0 ? "INVALID(fixture:empty-list)" : "INVALID(fixture:write-read)";
            string token = reason + ":" + artifact + ":" + field;
            if (!suiteUncovered.Contains(token)) suiteUncovered.Add(token);
            Logger.LogError("room-snapshot write-read " + reason + " artifact=" + artifact + " field=" + field
                + " writeCount=" + writeCount.ToString(CultureInfo.InvariantCulture)
                + " readCount=" + readCount.ToString(CultureInfo.InvariantCulture));
        }
    }

    // #297-a3 gob3e4: a role that is killed before its suite finishes (B in that window) must still
    // leave criteria-<role>.json behind: status=PENDING, count=0, explicit reason. It is replaced by
    // the real criteria file when the suite finishes.
    private void WritePendingCriteria()
    {
        WritePendingCriteria("pending: shared run has not started yet");
    }

    // gob3e5 checkpoint: rewrite the criteria artifact when the shared run starts, so a later stall
    // is described by the latest stage instead of the first PENDING snapshot.
    private void WritePendingCriteria(string pendingReason)
    {
        if (String.IsNullOrEmpty(output)) return;
        try
        {
            StringBuilder body = new StringBuilder();
            body.Append("{\n");
            JsonField(body, "schema", "1", true);
            JsonField(body, "kind", JsonStr("room-snapshot-criteria"), true);
            JsonField(body, "issue", issue.ToString(CultureInfo.InvariantCulture), true);
            JsonField(body, "lane", JsonStr("297-a3"), true);
            JsonField(body, "suiteRunId", JsonStr(suiteRunId), true);
            JsonField(body, "role", JsonStr(role), true);
            JsonField(body, "pid", Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture), true);
            JsonField(body, "suiteStatus", JsonStr("PENDING"), true);
            JsonField(body, "reason", JsonStr(pendingReason), true);
            JsonField(body, "utc", JsonStr(DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)), true);
            JsonField(body, "criteriaWriteCount", "0", true);
            JsonField(body, "criteria", "[]", false);
            body.Append("}\n");
            File.WriteAllText(Path.Combine(output, "criteria-" + role + ".json"), body.ToString(), new UTF8Encoding(false));
            AddStage("criteria-pending written");
        }
        catch (Exception pendingError)
        {
            Logger.LogWarning("room-snapshot pending criteria failed: " + pendingError.Message);
        }
    }

    private void WriteCriteriaFile()
    {
        if (String.IsNullOrEmpty(output)) return;
        try
        {
            StringBuilder body = new StringBuilder();
            body.Append("{\n");
            JsonField(body, "schema", "1", true);
            JsonField(body, "kind", JsonStr("room-snapshot-criteria"), true);
            JsonField(body, "issue", issue.ToString(CultureInfo.InvariantCulture), true);
            JsonField(body, "lane", JsonStr("297-a3"), true);
            JsonField(body, "suiteRunId", JsonStr(suiteRunId), true);
            JsonField(body, "role", JsonStr(role), true);
            JsonField(body, "pid", Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture), true);
            JsonField(body, "suiteStatus", JsonStr(suiteStatus), true);
            JsonField(body, "utc", JsonStr(DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)), true);
            JsonField(body, "criteriaWriteCount", criteriaRows.Count.ToString(CultureInfo.InvariantCulture), true);
            JsonField(body, "criteria", "[" + String.Join(",", criteriaRows.ToArray()) + "]", false);
            body.Append("}\n");
            string path = Path.Combine(output, "criteria-" + role + ".json");
            File.WriteAllText(path, body.ToString(), new UTF8Encoding(false));
            string readBack = ReadTextShared(path);
            int writeCount = criteriaRows.Count;
            int readCount = CountToken(readBack, "\"id\":");
            if (writeCount == 0)
            {
                // An empty criteria list is a classified outcome, never a silent pass. When cases
                // never ran the suite already carries its own INVALID; when the suite claims
                // SNAPSHOT_OBSERVED with no criteria rows the fixture itself is broken.
                string emptyState = String.Equals(suiteStatus, StatusObserved, StringComparison.Ordinal)
                    ? "INVALID(fixture:empty-list)" : "N/A(no-cases)";
                if (emptyState.StartsWith("INVALID", StringComparison.Ordinal))
                {
                    writeReadInvalid = true;
                    suiteUncovered.Add(emptyState);
                }
                AddWriteReadRow("criteria-" + role + ".json", "id", 0, readCount, readCount == 0);
                Logger.LogInfo("room-snapshot criteria empty state=" + emptyState + " readCount=" + readCount.ToString(CultureInfo.InvariantCulture));
                return;
            }
            AddWriteReadRow("criteria-" + role + ".json", "id", writeCount, readCount, writeCount == readCount && readCount > 0);
            Logger.LogInfo("room-snapshot criteria written count=" + writeCount.ToString(CultureInfo.InvariantCulture)
                + " readCount=" + readCount.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception criteriaError)
        {
            Logger.LogError("room-snapshot criteria write failed: " + criteriaError.ToString());
            AddWriteReadRow("criteria-" + role + ".json", "id", criteriaRows.Count, -1, false);
        }
    }

    // The v1 receipts stay on JsonUtility (contract shape), so the dropped-list risk is closed by
    // reading each written file back and comparing list lengths instead of trusting the writer.
    private void VerifyWrittenJsonLists()
    {
        try
        {
            string suitePath = Path.Combine(output, "suite-result.json");
            string suiteText = ReadTextShared(suitePath);
            int suiteCasesWritten = suiteCases.Count;
            AddWriteReadRow("suite-result.json", "caseId", suiteCasesWritten, CountToken(suiteText, "\"caseId\":"), suiteCasesWritten == CountToken(suiteText, "\"caseId\":"));
            AddWriteReadRow("suite-result.json", "receiptPath", suiteCasesWritten, CountToken(suiteText, "\"receiptPath\":"), suiteCasesWritten == CountToken(suiteText, "\"receiptPath\":"));
            for (int i = 0; i < suiteCases.Count; i++)
            {
                string relative = suiteCases[i].receiptPath;
                if (String.IsNullOrEmpty(relative)) continue;
                string text = ReadTextShared(Path.Combine(output, relative));
                AddWriteReadRow(relative, "path", suiteCases[i].snapshotCount,
                    CountToken(text, "\"path\":"), suiteCases[i].snapshotCount == CountToken(text, "\"path\":"));
                AddWriteReadRow(relative, "item", suiteCases[i].diffCount,
                    CountToken(text, "\"item\":"), suiteCases[i].diffCount == CountToken(text, "\"item\":"));
            }
        }
        catch (Exception verifyError)
        {
            Logger.LogError("room-snapshot write-read verification failed: " + verifyError.ToString());
            AddWriteReadRow("write-read-check", "exception", 1, 0, false);
        }
        WriteWriteReadCheckFile();
    }

    private void WriteWriteReadCheckFile()
    {
        try
        {
            Directory.CreateDirectory(output);
            StringBuilder rows = new StringBuilder();
            for (int i = 0; i < writeReadRows.Count; i++)
            {
                string[] parts = writeReadRows[i].Split('|');
                if (i > 0) rows.Append(',');
                rows.Append("{\"artifact\":").Append(JsonStr(parts[0]))
                    .Append(",\"field\":").Append(JsonStr(parts.Length > 1 ? parts[1] : ""))
                    .Append(",\"writeCount\":").Append(parts.Length > 2 ? parts[2] : "0")
                    .Append(",\"readCount\":").Append(parts.Length > 3 ? parts[3] : "0")
                    .Append(",\"ok\":").Append(parts.Length > 4 && parts[4] == "True" ? "true" : "false")
                    .Append('}');
            }
            StringBuilder body = new StringBuilder();
            body.Append("{\n");
            JsonField(body, "schema", "1", true);
            JsonField(body, "kind", JsonStr("room-snapshot-write-read-check"), true);
            JsonField(body, "issue", issue.ToString(CultureInfo.InvariantCulture), true);
            JsonField(body, "lane", JsonStr("297-a3"), true);
            JsonField(body, "role", JsonStr(role), true);
            JsonField(body, "suiteRunId", JsonStr(suiteRunId), true);
            JsonField(body, "writeReadInvalid", JsonBool(writeReadInvalid), true);
            JsonField(body, "rowsWriteCount", writeReadRows.Count.ToString(CultureInfo.InvariantCulture), true);
            JsonField(body, "rows", "[" + rows.ToString() + "]", false);
            body.Append("}\n");
            string path = Path.Combine(output, "write-read-check-" + role + ".json");
            File.WriteAllText(path, body.ToString(), new UTF8Encoding(false));
            string readBack = ReadTextShared(path);
            int readCount = CountToken(readBack, "\"artifact\":");
            Logger.LogInfo("room-snapshot write-read-check rows=" + writeReadRows.Count.ToString(CultureInfo.InvariantCulture)
                + " readCount=" + readCount.ToString(CultureInfo.InvariantCulture)
                + " invalid=" + BoolText(writeReadInvalid));
        }
        catch (Exception checkError)
        {
            Logger.LogError("room-snapshot write-read-check write failed: " + checkError.ToString());
        }
    }

    private void WriteSanityMarker(string markerStatus)
    {
        try
        {
            RoomSnapshotSanityMarker marker = new RoomSnapshotSanityMarker();
            marker.schema = 1;
            marker.kind = "sanity-ready";
            marker.issue = issue;
            marker.status = markerStatus;
            marker.suiteRunId = suiteRunId;
            marker.pid = Process.GetCurrentProcess().Id;
            marker.role = role;
            marker.mode = mode;
            marker.root = root;
            marker.output = output;
            marker.bepInExRoot = Paths.BepInExRootPath;
            marker.fixtureSha256 = fixtureSha256;
            marker.candidateSha256 = identityCandidateSha256;
            marker.deployedSha256 = identityDeployedSha256;
            marker.argv = argv;
            marker.frame = Time.frameCount;
            marker.gameManagerReady = GameManager.Instance != null;
            marker.utc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "sanity-ready-" + role + ".json"),
                JsonUtility.ToJson(marker, true), new UTF8Encoding(false));
            Logger.LogInfo("room-snapshot sanity marker " + markerStatus + " pid="
                + marker.pid.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception markerError)
        {
            Logger.LogWarning("room-snapshot sanity marker failed: " + markerError.Message);
        }
    }

    private bool ModeMatchesRoom()
    {
        bool boss = RoomCategoryEnumIsBoss();
        return mode == "boss" ? boss : !boss;
    }

    private string RoomCategory()
    {
        try { return trackedRoom.area.PrototypeRoomCategory.ToString(); }
        catch (Exception) { return "unknown"; }
    }

    private bool RoomCategoryEnumIsBoss()
    {
        try { return trackedRoom.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS; }
        catch (Exception) { return false; }
    }

    private IEnumerator SeekCombatRoom(Action<bool> done)
    {
        List<RoomHandler> rooms = null;
        try { rooms = GameManager.Instance.Dungeon.data.rooms; }
        catch (Exception) { }
        if (rooms == null)
        {
            done(false);
            yield break;
        }
        List<RoomHandler> candidates = new List<RoomHandler>();
        for (int i = 0; i < rooms.Count; i++)
        {
            RoomHandler room = rooms[i];
            if (room == null || room == trackedRoom) continue;
            try
            {
                if (room.area.PrototypeRoomCategory != PrototypeDungeonRoom.RoomCategory.NORMAL) continue;
                if (room.area.PrototypeRoomNormalSubcategory != PrototypeDungeonRoom.RoomNormalSubCategory.COMBAT) continue;
            }
            catch (Exception) { continue; }
            candidates.Add(room);
        }
        candidates.Sort(CompareRooms);
        int limit = Math.Min(2, candidates.Count);
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        for (int i = 0; i < limit; i++)
        {
            RoomHandler candidate = candidates[i];
            // #298 form: WarpToPoint(room.area.UnitCenter). AttemptTeleportToRoom drives
            // PlayerController.HandleTeleport and NREs when used right after the floor intro.
            try { player.WarpToPoint(candidate.area.UnitCenter, false, true); }
            catch (Exception) { continue; }
            yield return StartCoroutine(Wait("combat room entry", delegate { return player.CurrentRoom == candidate; }, 60f));
            if (finished) yield break;
            if (player.CurrentRoom != candidate) continue;
            float enemyStart = Time.realtimeSinceStartup;
            while (ActiveEnemyCountFor(candidate) == 0 && Time.realtimeSinceStartup - enemyStart < 10f)
            {
                yield return null;
            }
            if (ActiveEnemyCountFor(candidate) > 0)
            {
                trackedRoom = candidate;
                done(true);
                yield break;
            }
        }
        done(false);
    }

    private int ActiveEnemyCountFor(RoomHandler room)
    {
        try
        {
            List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            return enemies == null ? 0 : enemies.Count;
        }
        catch (Exception) { return 0; }
    }

    private static int CompareRooms(RoomHandler left, RoomHandler right)
    {
        string a = left != null ? left.GetRoomName() : null;
        string b = right != null ? right.GetRoomName() : null;
        return String.CompareOrdinal(a, b);
    }

    private RoomSnapshotV1 Capture(string kind)
    {
        RoomSnapshotV1 snap = new RoomSnapshotV1();
        snap.issue = issue;
        snap.runId = suiteRunId + "-" + currentCaseId;
        snap.suiteRunId = suiteRunId;
        snap.caseId = currentCaseId;
        snap.repeatIndex = currentRepeatIndex;
        snap.mode = currentAction;
        snap.room = new RoomScopeV1();
        snap.room.name = trackedRoom.GetRoomName();
        snap.room.guid = RoomGuid();
        snap.room.category = RoomCategory();
        snap.room.baseX = trackedRoom.area.basePosition.x;
        snap.room.baseY = trackedRoom.area.basePosition.y;
        snap.room.width = trackedRoom.area.dimensions.x;
        snap.room.height = trackedRoom.area.dimensions.y;
        snap.room.procedural = trackedRoom.area.IsProceduralRoom;
        try
        {
            snap.room.visibility = trackedRoom.visibility.ToString();
            snap.room.visibilityCurrent = trackedRoom.visibility == RoomHandler.VisibilityStatus.CURRENT;
        }
        catch (Exception) { }
        snap.camera = new CameraScopeV1();
        snap.camera.view = "room";
        snap.camera.zoom = CameraZoom();
        snap.entry = new EntryScopeV1();
        snap.entry.frame = Time.frameCount;
        snap.entry.seconds = Time.time;
        snap.entry.phase = kind;
        snap.enemies = CaptureEnemies();
        snap.decorations = CaptureDecorations();
        snap.boss = CaptureBossIntro();
        return snap;
    }

    private float CameraZoom()
    {
        try
        {
            if (Camera.main != null) return Camera.main.orthographicSize;
        }
        catch (Exception) { }
        return 0f;
    }

    private string RoomGuid()
    {
        try
        {
            if (trackedRoom.area.prototypeRoom != null) return trackedRoom.area.prototypeRoom.GUID;
            if (trackedRoom.area.runtimePrototypeData != null) return trackedRoom.area.runtimePrototypeData.GUID;
        }
        catch (Exception) { }
        return null;
    }

    private List<EnemySnapshotV1> CaptureEnemies()
    {
        List<EnemySnapshotV1> result = new List<EnemySnapshotV1>();
        List<AIActor> enemies = trackedRoom.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
        if (enemies == null) return result;
        List<AIActor> ordered = new List<AIActor>(enemies);
        ordered.Sort(CompareActors);
        for (int i = 0; i < ordered.Count; i++)
        {
            AIActor actor = ordered[i];
            if (actor == null) continue;
            EnemySnapshotV1 row = new EnemySnapshotV1();
            row.slot = i;
            int instanceId = actor.GetInstanceID();
            row.enemyGuid = SafeGuid(actor);
            row.name = actor.name;
            Vector2 position = actor.transform.position;
            IntVector2 cell = position.ToIntVector2(VectorConversions.Floor);
            row.cellX = cell.x;
            row.cellY = cell.y;
            row.posX = position.x;
            row.posY = position.y;
            try
            {
                row.health = actor.healthHaver != null ? actor.healthHaver.GetCurrentHealth() : 0f;
                row.maxHealth = actor.healthHaver != null ? actor.healthHaver.GetMaxHealth() : 0f;
            }
            catch (Exception) { }
            row.spawnGroup = "active-enemies";
            row.wave = 0;
            int spawnFrame;
            if (spawnFrames.TryGetValue(instanceId, out spawnFrame))
            {
                row.spawnFrame = spawnFrame;
                row.phase = Time.frameCount - spawnFrame <= 2 ? "enter" : (actor.IsGone ? "exit" : "combat");
            }
            else
            {
                row.spawnFrame = -1;
                row.phase = actor.IsGone ? "exit" : "combat";
            }
            int firstSeen;
            if (!firstSeenFrames.TryGetValue(instanceId, out firstSeen))
            {
                firstSeen = Time.frameCount;
                firstSeenFrames[instanceId] = firstSeen;
            }
            row.firstSeenFrame = firstSeen;
            row.clip = CurrentClip(actor);
            row.rendererEnabled = RendererEnabled(actor);
            row.vfx = CaptureVfxNames(actor);
            result.Add(row);
        }
        return result;
    }

    private static List<string> CaptureVfxNames(AIActor actor)
    {
        List<string> names = new List<string>();
        try
        {
            ParticleSystem[] systems = actor.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < systems.Length && names.Count < 16; i++)
            {
                if (systems[i] != null && !String.IsNullOrEmpty(systems[i].name)) names.Add(systems[i].name);
            }
        }
        catch (Exception) { }
        return names;
    }

    private static int CompareActors(AIActor left, AIActor right)
    {
        string a = SafeGuid(left);
        string b = SafeGuid(right);
        int byGuid = String.CompareOrdinal(a, b);
        if (byGuid != 0) return byGuid;
        return left.transform.position.x.CompareTo(right.transform.position.x);
    }

    private static string SafeGuid(AIActor actor)
    {
        try { return actor != null && actor.EnemyGuid != null ? actor.EnemyGuid : "unknown"; }
        catch (Exception) { return "unknown"; }
    }

    private static string CurrentClip(AIActor actor)
    {
        try
        {
            tk2dSpriteAnimator animator = actor.GetComponent<tk2dSpriteAnimator>();
            if (animator != null && animator.CurrentClip != null) return animator.CurrentClip.name;
        }
        catch (Exception) { }
        return null;
    }

    private static bool RendererEnabled(AIActor actor)
    {
        try
        {
            tk2dSprite sprite = actor.GetComponent<tk2dSprite>();
            return sprite != null && sprite.renderer != null && sprite.renderer.enabled;
        }
        catch (Exception) { return false; }
    }

    private List<DecorationSnapshotV1> CaptureDecorations()
    {
        List<DecorationSnapshotV1> result = new List<DecorationSnapshotV1>();
        try
        {
            List<DungeonDoorController> doors = trackedRoom.connectedDoors;
            if (doors != null)
            {
                for (int i = 0; i < doors.Count; i++)
                {
                    DungeonDoorController door = doors[i];
                    if (door == null) continue;
                    DecorationSnapshotV1 row = NewDecoration("Door", door.name, door.transform.position, false);
                    row.visible = door.gameObject.activeInHierarchy;
                    row.materialState = (door.IsOpen ? "open" : "closed") + ";locked=" + door.isLocked.ToString()
                        + ";mode=" + door.Mode.ToString();
                    result.Add(row);
                }
            }
        }
        catch (Exception doorError)
        {
            uncovered.Add("DOOR_SCAN_FAILED:" + doorError.GetType().Name);
        }
        MinorBreakable[] minors = UnityEngine.Object.FindObjectsOfType<MinorBreakable>();
        for (int i = 0; i < minors.Length; i++)
        {
            MinorBreakable minor = minors[i];
            if (minor == null || !InRoom(minor.transform.position)) continue;
            DecorationSnapshotV1 row = NewDecoration("MinorBreakable", minor.name, minor.transform.position, true);
            row.broken = minor.IsBroken;
            row.visible = minor.gameObject.activeInHierarchy;
            result.Add(row);
        }
        FlippableCover[] covers = UnityEngine.Object.FindObjectsOfType<FlippableCover>();
        for (int i = 0; i < covers.Length; i++)
        {
            FlippableCover cover = covers[i];
            if (cover == null || !InRoom(cover.transform.position)) continue;
            DecorationSnapshotV1 row = NewDecoration("FlippableCover", cover.name, cover.transform.position, true);
            row.visible = cover.gameObject.activeInHierarchy;
            result.Add(row);
        }
        TallGrassPatch[] grasses = UnityEngine.Object.FindObjectsOfType<TallGrassPatch>();
        for (int i = 0; i < grasses.Length; i++)
        {
            TallGrassPatch grass = grasses[i];
            if (grass == null || !InRoom(grass.transform.position)) continue;
            DecorationSnapshotV1 row = NewDecoration("TallGrassPatch", grass.name, grass.transform.position, true);
            row.visible = grass.gameObject.activeInHierarchy;
            result.Add(row);
        }
        DecalObject[] decals = UnityEngine.Object.FindObjectsOfType<DecalObject>();
        for (int i = 0; i < decals.Length; i++)
        {
            DecalObject decal = decals[i];
            if (decal == null || !InRoom(decal.transform.position)) continue;
            DecorationSnapshotV1 row = NewDecoration("DecalObject", decal.name, decal.transform.position, true);
            row.visible = decal.gameObject.activeInHierarchy;
            result.Add(row);
        }
        Light[] lights = UnityEngine.Object.FindObjectsOfType<Light>();
        for (int i = 0; i < lights.Length; i++)
        {
            Light light = lights[i];
            if (light == null || !InRoom(light.transform.position)) continue;
            DecorationSnapshotV1 row = NewDecoration("Light", light.name, light.transform.position, true);
            row.visible = light.enabled;
            row.materialState = "intensity=" + light.intensity.ToString("0.###", CultureInfo.InvariantCulture);
            result.Add(row);
        }
        return result;
    }

    private bool InRoom(Vector2 position)
    {
        IntVector2 cell = position.ToIntVector2(VectorConversions.Floor);
        IntVector2 origin = trackedRoom.area.basePosition;
        IntVector2 size = trackedRoom.area.dimensions;
        return cell.x >= origin.x && cell.y >= origin.y && cell.x < origin.x + size.x && cell.y < origin.y + size.y;
    }

    private static DecorationSnapshotV1 NewDecoration(string kind, string name, Vector2 position, bool roomBoundsOnly)
    {
        DecorationSnapshotV1 row = new DecorationSnapshotV1();
        row.kind = kind;
        row.name = name;
        IntVector2 cell = position.ToIntVector2(VectorConversions.Floor);
        row.cellX = cell.x;
        row.cellY = cell.y;
        row.posX = position.x;
        row.posY = position.y;
        row.present = true;
        row.visible = true;
        if (!roomBoundsOnly) row.note = "outside-room-bounds";
        return row;
    }

    private BossIntroSnapshotV1 CaptureBossIntro()
    {
        BossIntroSnapshotV1 snap = new BossIntroSnapshotV1();
        snap.skipPath = skipPath;
        GenericIntroDoer doer = FindIntroDoer();
        if (doer == null)
        {
            snap.introDoer = "none";
            return snap;
        }
        snap.introDoer = "GenericIntroDoer";
        int phase = GetIntField(doer, "m_currentPhase", -1);
        if (phase >= 0)
        {
            snap.phases.Add(phase.ToString(CultureInfo.InvariantCulture));
            snap.phaseFrames.Add(Time.frameCount);
        }
        if (!String.IsNullOrEmpty(doer.BossMusicEvent)) snap.musicEvents.Add(doer.BossMusicEvent);
        if (!String.IsNullOrEmpty(doer.introAnim)) snap.clips.Add(doer.introAnim);
        if (!String.IsNullOrEmpty(doer.preIntroAnim)) snap.clips.Add(doer.preIntroAnim);
        return snap;
    }

    private GenericIntroDoer FindIntroDoer()
    {
        try
        {
            List<GenericIntroDoer> doers = trackedRoom.GetComponentsInRoom<GenericIntroDoer>();
            if (doers != null && doers.Count > 0) return doers[0];
        }
        catch (Exception) { }
        return null;
    }

    private IEnumerator ObserveIntro(RoomSnapshotV1 snapshot)
    {
        GenericIntroDoer doer = FindIntroDoer();
        if (doer == null)
        {
            snapshot.boss.introDoer = "none";
            uncovered.Add("INTRO_DOER_NOT_FOUND");
            yield break;
        }
        int lastPhase = -2;
        bool requested = false;
        float started = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - started < seconds)
        {
            doer = FindIntroDoer();
            if (doer == null) break;
            int phase = GetIntField(doer, "m_currentPhase", -1);
            if (phase != lastPhase)
            {
                snapshot.boss.phases.Add(phase.ToString(CultureInfo.InvariantCulture));
                snapshot.boss.phaseFrames.Add(Time.frameCount);
                lastPhase = phase;
            }
            if (phase == 3) snapshot.boss.bossCardSeen = true;
            if (skipPath == "on" && !requested) requested = RequestSkip(doer);
            if (skipPath == "mid" && !requested && phase >= midPhase) requested = RequestSkip(doer);
            if (phase > 5) break;
            yield return null;
        }
        if (skipPath != "off" && !requested) uncovered.Add("INTRO_SKIP_FIELD_UNAVAILABLE");
    }

    private bool RequestSkip(GenericIntroDoer doer)
    {
        try
        {
            FieldInfo field = typeof(GenericIntroDoer).GetField("m_singleFrameSkipDelay", BindingFlags.Instance | BindingFlags.NonPublic);
            if (field == null) return false;
            Type triboolType = field.FieldType;
            FieldInfo ready = triboolType.GetField("Ready", BindingFlags.Static | BindingFlags.Public);
            if (ready == null) return false;
            field.SetValue(doer, ready.GetValue(null));
            return true;
        }
        catch (Exception) { return false; }
    }

    private int GetIntField(object target, string name, int fallback)
    {
        try
        {
            FieldInfo field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            if (field == null) return fallback;
            object value = field.GetValue(target);
            if (value is int) return (int)value;
            if (value is Enum) return Convert.ToInt32(value, CultureInfo.InvariantCulture);
        }
        catch (Exception) { }
        return fallback;
    }

    private IEnumerator LeaveRoom(Action<bool> done)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        RoomHandler destination = null;
        try
        {
            for (int pass = 0; pass < 2 && destination == null; pass++)
            {
                for (int i = 0; i < trackedRoom.connectedRooms.Count; i++)
                {
                    RoomHandler candidate = trackedRoom.connectedRooms[i];
                    if (candidate == null || candidate == trackedRoom) continue;
                    if (pass == 0 && candidate.visibility != RoomHandler.VisibilityStatus.VISITED) continue;
                    destination = candidate;
                    break;
                }
            }
        }
        catch (Exception) { }
        if (destination == null)
        {
            done(false);
            yield break;
        }
        try { player.AttemptTeleportToRoom(destination, true, true); }
        catch (Exception)
        {
            done(false);
            yield break;
        }
        int frames = 0;
        while (player.CurrentRoom == trackedRoom && frames < 300)
        {
            frames++;
            yield return null;
        }
        done(player.CurrentRoom != trackedRoom);
    }

    private IEnumerator EnterRoom(RoomHandler room, Action<bool> done)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        try { player.AttemptTeleportToRoom(room, true, true); }
        catch (Exception)
        {
            done(false);
            yield break;
        }
        int frames = 0;
        while (player.CurrentRoom != room && frames < 300)
        {
            frames++;
            yield return null;
        }
        done(player.CurrentRoom == room);
    }

    private IEnumerator ClearActiveEnemies()
    {
        List<AIActor> enemies = trackedRoom.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
        if (enemies == null) yield break;
        List<AIActor> copy = new List<AIActor>(enemies);
        for (int i = 0; i < copy.Count; i++)
        {
            AIActor actor = copy[i];
            if (actor == null) continue;
            try { trackedRoom.DeregisterEnemy(actor, true); }
            catch (Exception deregisterError) { uncovered.Add("RESPAWN_DEREGISTER_FAILED:" + deregisterError.GetType().Name); }
            UnityEngine.Object.Destroy(actor.gameObject);
            yield return null;
        }
    }

    private IEnumerator RespawnFromSnapshot(RoomSnapshotV1 snapshot)
    {
        for (int i = 0; i < snapshot.enemies.Count; i++)
        {
            EnemySnapshotV1 row = snapshot.enemies[i];
            if (String.IsNullOrEmpty(row.enemyGuid) || row.enemyGuid == "unknown")
            {
                uncovered.Add("RESPAWN_PREFAB_MISSING:" + row.slot.ToString(CultureInfo.InvariantCulture));
                continue;
            }
            AIActor prefab = LoadEnemyPrefab(row.enemyGuid);
            if (prefab == null)
            {
                uncovered.Add("RESPAWN_PREFAB_MISSING:" + row.enemyGuid);
                continue;
            }
            AIActor spawned = null;
            try { spawned = AIActor.Spawn(prefab, new Vector2(row.posX, row.posY), trackedRoom, true); }
            catch (Exception spawnError)
            {
                uncovered.Add("RESPAWN_SPAWN_FAILED:" + row.enemyGuid + ":" + spawnError.GetType().Name);
            }
            if (spawned != null) spawnFrames[spawned.GetInstanceID()] = Time.frameCount;
            yield return null;
        }
    }

    private AIActor LoadEnemyPrefab(string enemyGuid)
    {
        try { return EnemyDatabase.GetOrLoadByGuid(enemyGuid); }
        catch (Exception) { return null; }
    }

    private void Diff(RoomSnapshotV1 expected, RoomSnapshotV1 observed)
    {
        DiffEnemies(expected, observed);
        DiffDecorations(expected, observed);
        SnapshotDiffV1 room = new SnapshotDiffV1();
        room.item = "room";
        room.expected = expected.room.name + "/" + expected.room.category;
        room.observed = observed.room.name + "/" + observed.room.category;
        room.equal = expected.room.name == observed.room.name && expected.room.category == observed.room.category;
        room.reason = room.equal ? null : "room identity changed";
        diffs.Add(room);
    }

    private void DiffEnemies(RoomSnapshotV1 expected, RoomSnapshotV1 observed)
    {
        List<bool> matched = new List<bool>();
        for (int i = 0; i < observed.enemies.Count; i++) matched.Add(false);
        for (int i = 0; i < expected.enemies.Count; i++)
        {
            EnemySnapshotV1 want = expected.enemies[i];
            int found = -1;
            for (int j = 0; j < observed.enemies.Count; j++)
            {
                if (matched[j]) continue;
                EnemySnapshotV1 have = observed.enemies[j];
                if (have.enemyGuid != want.enemyGuid) continue;
                float dx = have.posX - want.posX;
                float dy = have.posY - want.posY;
                if (Math.Sqrt(dx * dx + dy * dy) <= 0.25f) { found = j; break; }
            }
            SnapshotDiffV1 row = new SnapshotDiffV1();
            row.item = "enemy[" + want.slot.ToString(CultureInfo.InvariantCulture) + "]:" + want.enemyGuid;
            row.expected = want.posX.ToString("0.###", CultureInfo.InvariantCulture) + ","
                + want.posY.ToString("0.###", CultureInfo.InvariantCulture) + ",hp="
                + want.health.ToString("0.##", CultureInfo.InvariantCulture);
            if (found >= 0)
            {
                matched[found] = true;
                EnemySnapshotV1 have = observed.enemies[found];
                row.observed = have.posX.ToString("0.###", CultureInfo.InvariantCulture) + ","
                    + have.posY.ToString("0.###", CultureInfo.InvariantCulture) + ",hp="
                    + have.health.ToString("0.##", CultureInfo.InvariantCulture);
                bool healthEqual = Math.Abs(have.health - want.health) <= 0.5f;
                bool phaseKnown = have.phase != null;
                row.equal = healthEqual && phaseKnown;
                row.reason = row.equal ? null : (phaseKnown ? "health differs" : "phase-not-observed");
            }
            else
            {
                row.observed = "missing-or-mismatched";
                row.equal = false;
                row.reason = "enemy guid/position not restored";
            }
            diffs.Add(row);
        }
        for (int j = 0; j < observed.enemies.Count; j++)
        {
            if (matched[j]) continue;
            EnemySnapshotV1 have = observed.enemies[j];
            SnapshotDiffV1 row = new SnapshotDiffV1();
            row.item = "enemy-extra[" + have.slot.ToString(CultureInfo.InvariantCulture) + "]:" + have.enemyGuid;
            row.expected = "absent";
            row.observed = have.posX.ToString("0.###", CultureInfo.InvariantCulture) + ","
                + have.posY.ToString("0.###", CultureInfo.InvariantCulture);
            row.equal = false;
            row.reason = "enemy not present in baseline";
            diffs.Add(row);
        }
    }

    private void DiffDecorations(RoomSnapshotV1 expected, RoomSnapshotV1 observed)
    {
        List<bool> matched = new List<bool>();
        for (int i = 0; i < observed.decorations.Count; i++) matched.Add(false);
        for (int i = 0; i < expected.decorations.Count; i++)
        {
            DecorationSnapshotV1 want = expected.decorations[i];
            int found = -1;
            for (int j = 0; j < observed.decorations.Count; j++)
            {
                if (matched[j]) continue;
                DecorationSnapshotV1 have = observed.decorations[j];
                if (have.kind != want.kind) continue;
                float dx = have.posX - want.posX;
                float dy = have.posY - want.posY;
                if (Math.Sqrt(dx * dx + dy * dy) <= 1f) { found = j; break; }
            }
            SnapshotDiffV1 row = new SnapshotDiffV1();
            row.item = "decor[" + want.kind + "]:" + want.name;
            row.expected = "present=" + want.present + " visible=" + want.visible + " broken=" + want.broken
                + (want.materialState == null ? "" : " state=" + want.materialState);
            if (found >= 0)
            {
                matched[found] = true;
                DecorationSnapshotV1 have = observed.decorations[found];
                row.observed = "present=" + have.present + " visible=" + have.visible + " broken=" + have.broken
                    + (have.materialState == null ? "" : " state=" + have.materialState);
                row.equal = want.present == have.present && want.visible == have.visible && want.broken == have.broken
                    && (want.materialState == null || want.materialState == have.materialState);
                row.reason = row.equal ? null : "decoration state not restored";
            }
            else
            {
                row.observed = "missing";
                row.equal = false;
                row.reason = "decoration missing after restore";
            }
            diffs.Add(row);
        }
    }

    private void AddSnapshot(string kind, RoomSnapshotV1 snapshot)
    {
        string relativeDir = "snapshots/" + SafeName(currentCaseId);
        string directory = Path.Combine(output, relativeDir);
        Directory.CreateDirectory(directory);
        string fileName = kind + "-" + (snapshots.Count + 1).ToString(CultureInfo.InvariantCulture) + ".json";
        string file = Path.Combine(directory, fileName);
        string json = JsonUtility.ToJson(snapshot, true);
        File.WriteAllText(file, json, new UTF8Encoding(false));
        SnapshotRefV1 reference = new SnapshotRefV1();
        reference.path = relativeDir + "/" + fileName;
        reference.sha256 = Sha256Text(json);
        reference.kind = kind;
        snapshots.Add(reference);
    }

    private void RunNegativeControls(RoomSnapshotV1 baseline)
    {
        SnapshotReceiptV1 probe = BuildReceipt(StatusObserved, null);
        probe.candidateSha256 = "";
        negativeControls.Add(Negative("schema-missing-candidate-sha", !ValidateReceipt(probe)));
        SnapshotReceiptV1 probeRunId = BuildReceipt(StatusObserved, null);
        probeRunId.runId = "";
        negativeControls.Add(Negative("schema-missing-run-id", !ValidateReceipt(probeRunId)));
        SnapshotReceiptV1 probeArgv = BuildReceipt(StatusObserved, null);
        probeArgv.argv = new string[0];
        negativeControls.Add(Negative("schema-missing-argv", !ValidateReceipt(probeArgv)));
        SnapshotReceiptV1 probeCamera = BuildReceipt(StatusObserved, null);
        probeCamera.cameraView = "native";
        negativeControls.Add(Negative("schema-native-camera-view-rejected", !ValidateReceipt(probeCamera)));
        SnapshotReceiptV1 probeAcceptance = BuildReceipt(StatusObserved, null);
        probeAcceptance.productAcceptance = true;
        negativeControls.Add(Negative("schema-product-acceptance-true-rejected", !ValidateReceipt(probeAcceptance)));
        if (baseline != null && baseline.enemies.Count > 0)
        {
            RoomSnapshotV1 perturbed = CloneSnapshot(baseline);
            perturbed.enemies[0].posX = perturbed.enemies[0].posX + 1f;
            int before = diffs.Count;
            Diff(baseline, perturbed);
            bool detected = false;
            for (int i = before; i < diffs.Count; i++) if (!diffs[i].equal) detected = true;
            diffs.RemoveRange(before, diffs.Count - before);
            negativeControls.Add(Negative("diff-detects-position-perturbation", detected));
            RoomSnapshotV1 missing = CloneSnapshot(baseline);
            missing.enemies.RemoveAt(0);
            before = diffs.Count;
            Diff(baseline, missing);
            detected = false;
            for (int i = before; i < diffs.Count; i++) if (!diffs[i].equal) detected = true;
            diffs.RemoveRange(before, diffs.Count - before);
            negativeControls.Add(Negative("diff-detects-missing-enemy", detected));
        }
        else
        {
            uncovered.Add("NEGATIVE_CONTROL_DIFF_SKIPPED:no-enemies");
        }
        for (int i = 0; i < negativeControls.Count; i++)
        {
            if (!negativeControls[i].passed) uncovered.Add("NEGATIVE_CONTROL_FAILED:" + negativeControls[i].name);
        }
    }

    private static RoomSnapshotV1 CloneSnapshot(RoomSnapshotV1 snapshot)
    {
        return JsonUtility.FromJson<RoomSnapshotV1>(JsonUtility.ToJson(snapshot));
    }

    private static NegativeControlV1 Negative(string name, bool passed)
    {
        NegativeControlV1 control = new NegativeControlV1();
        control.name = name;
        control.passed = passed;
        control.detail = passed ? "failed-as-expected" : "fixture accepted an invalid artifact";
        return control;
    }

    private bool ValidateReceipt(SnapshotReceiptV1 receipt)
    {
        if (receipt == null) return false;
        if (String.IsNullOrEmpty(receipt.runId)) return false;
        if (receipt.argv == null || receipt.argv.Length == 0) return false;
        if (!IsSha256(receipt.candidateSha256)) return false;
        if (!IsSha256(receipt.fixtureSha256)) return false;
        if (receipt.cameraView != "room") return false;
        if (receipt.productAcceptance) return false;
        if (receipt.snapshots == null || receipt.snapshots.Count == 0) return false;
        return true;
    }

    private static bool IsSha256(string value)
    {
        if (String.IsNullOrEmpty(value) || value.Length != 64) return false;
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            bool hex = (c >= 48 && c <= 57) || (c >= 65 && c <= 70) || (c >= 97 && c <= 102);
            if (!hex) return false;
        }
        return true;
    }

    private SnapshotReceiptV1 BuildReceipt(string receiptStatus, string receiptError)
    {
        SnapshotReceiptV1 receipt = new SnapshotReceiptV1();
        receipt.issue = issue;
        receipt.runId = suiteRunId + "-" + currentCaseId;
        receipt.suiteRunId = suiteRunId;
        receipt.caseId = currentCaseId;
        receipt.action = currentAction;
        receipt.repeatIndex = currentRepeatIndex;
        receipt.repeatsRequested = repeat;
        receipt.observeFrames = observeFrames;
        receipt.status = receiptStatus;
        receipt.error = receiptError;
        receipt.argv = argv;
        receipt.candidateSha256 = identityCandidateSha256;
        receipt.fixtureSha256 = fixtureSha256;
        receipt.deployedSha256 = identityDeployedSha256;
        receipt.cameraView = "room";
        receipt.cameraZoom = CameraZoom();
        receipt.roleMode = roleMode;
        receipt.roleA = role == "A" ? role : null;
        receipt.roleB = role == "B" ? role : null;
        receipt.launchStartUtc = launchStartUtcString;
        receipt.launchEndUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        receipt.launchSeconds = Time.realtimeSinceStartup - launchStartedRealtime;
        receipt.windowStartFrame = windowStartFrame;
        receipt.windowEndFrame = windowEndFrame;
        receipt.windowFrames = Math.Max(0, windowEndFrame - windowStartFrame);
        receipt.observationDrops = observationDrops;
        receipt.nativeUnityExecution = nativeUnityExecution;
        receipt.productAcceptance = false;
        receipt.snapshots = new List<SnapshotRefV1>(snapshots);
        receipt.diffs = new List<SnapshotDiffV1>(diffs);
        receipt.negativeControls = new List<NegativeControlV1>(negativeControls);
        receipt.uncovered = new List<string>(uncovered);
        return receipt;
    }

    private void WriteCaseReceipt()
    {
        try
        {
            SnapshotReceiptV1 receipt = BuildReceipt(currentCaseStatus, currentCaseError);
            Directory.CreateDirectory(output);
            string fileName = "result-" + SafeName(currentCaseId) + ".json";
            string path = Path.Combine(output, fileName);
            string json = JsonUtility.ToJson(receipt, true);
            File.WriteAllText(path, json, new UTF8Encoding(false));
            SuiteCaseV1 row = new SuiteCaseV1();
            row.caseId = currentCaseId;
            row.action = currentAction;
            row.repeatIndex = currentRepeatIndex;
            row.status = currentCaseStatus;
            row.receiptPath = fileName;
            row.receiptSha256 = Sha256Text(json);
            row.snapshotCount = snapshots.Count;
            row.diffCount = diffs.Count;
            int unequal = 0;
            for (int i = 0; i < diffs.Count; i++) if (!diffs[i].equal) unequal++;
            row.unequalDiffs = unequal;
            row.uncoveredCount = uncovered.Count;
            suiteCases.Add(row);
            for (int i = 0; i < uncovered.Count; i++)
            {
                if (!suiteUncovered.Contains(uncovered[i])) suiteUncovered.Add(uncovered[i]);
            }
        }
        catch (Exception receiptError)
        {
            Logger.LogError("room-snapshot case receipt failed: " + receiptError.ToString());
            suiteUncovered.Add("CASE_RECEIPT_WRITE_FAILED:" + currentCaseId + ":" + receiptError.GetType().Name);
        }
    }

    private SuiteReceiptV1 BuildSuiteReceipt(string finalStatus, string finalError)
    {
        SuiteReceiptV1 suite = new SuiteReceiptV1();
        suite.issue = issue;
        suite.suiteRunId = suiteRunId;
        suite.status = finalStatus;
        suite.error = finalError;
        suite.argv = argv;
        suite.mode = mode;
        suite.roleMode = roleMode;
        suite.roleA = role == "A" ? role : null;
        suite.roleB = role == "B" ? role : null;
        suite.cameraView = "room";
        suite.candidateSha256 = identityCandidateSha256;
        suite.fixtureSha256 = fixtureSha256;
        suite.deployedSha256 = identityDeployedSha256;
        suite.launchStartUtc = launchStartUtcString;
        suite.launchEndUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        suite.launchSeconds = Time.realtimeSinceStartup - launchStartedRealtime;
        suite.wallClockSeconds = Time.realtimeSinceStartup - suiteStartedRealtime;
        suite.windowStartFrame = windowStartFrame;
        suite.windowEndFrame = windowEndFrame;
        suite.windowFrames = Math.Max(0, windowEndFrame - windowStartFrame);
        suite.repeatsRequested = repeat;
        suite.observeFrames = observeFrames;
        suite.nativeUnityExecution = nativeUnityExecution;
        suite.productAcceptance = false;
        suite.cases = new List<SuiteCaseV1>(suiteCases);
        suite.uncovered = new List<string>(suiteUncovered);
        return suite;
    }

    private void FinishSuite(string finalStatus, string finalError)
    {
        if (finished) return;
        finished = true;
        active = false;
        suiteStatus = finalStatus;
        status = finalStatus;
        error = finalError;
        try
        {
            SuiteReceiptV1 suite = BuildSuiteReceipt(finalStatus, finalError);
            Directory.CreateDirectory(output);
            string suitePath = Path.Combine(output, "suite-result.json");
            File.WriteAllText(suitePath, JsonUtility.ToJson(suite, true), new UTF8Encoding(false));
            // #297-a3 hard gate 7: every list-bearing artifact is read back and counted; an empty
            // readback of a non-empty in-memory list is a classified INVALID, never a silent pass.
            WriteCriteriaFile();
            VerifyWrittenJsonLists();
            if (writeReadInvalid && suiteUncovered.Count != suite.uncovered.Count)
            {
                // The verification rows became uncovered items after the first write, so rewrite the
                // suite once with them included (same shape, v1 unchanged).
                SuiteReceiptV1 rewritten = BuildSuiteReceipt(finalStatus, finalError);
                File.WriteAllText(suitePath, JsonUtility.ToJson(rewritten, true), new UTF8Encoding(false));
            }
            File.WriteAllText(Path.Combine(output, "done.txt"), suiteStatus, new UTF8Encoding(false));
            if (!String.IsNullOrEmpty(error)) File.WriteAllText(Path.Combine(output, "fixture-error.txt"), error, new UTF8Encoding(false));
            Logger.LogInfo("room-snapshot fixture finished status=" + suiteStatus + " cases="
                + suiteCases.Count.ToString(CultureInfo.InvariantCulture)
                + " criteria=" + criteriaRows.Count.ToString(CultureInfo.InvariantCulture)
                + " writeReadInvalid=" + BoolText(writeReadInvalid));
        }
        catch (Exception writeError)
        {
            Logger.LogError("room-snapshot suite receipt write failed: " + writeError.ToString());
        }
        Application.Quit();
    }

    private static string SafeName(string value)
    {
        if (String.IsNullOrEmpty(value)) return "case";
        StringBuilder text = new StringBuilder(value.Length);
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            bool keep = (c >= 48 && c <= 57) || (c >= 65 && c <= 90) || (c >= 97 && c <= 122)
                || c == 45 || c == 46 || c == 95;
            text.Append(keep ? c : '_');
        }
        return text.ToString();
    }

    private static string Sha256File(string path)
    {
        try
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(stream);
                StringBuilder text = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) text.Append(hash[i].ToString("X2", CultureInfo.InvariantCulture));
                return text.ToString();
            }
        }
        catch (Exception) { return null; }
    }

    private static string Sha256Text(string text)
    {
        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(new UTF8Encoding(false).GetBytes(text));
            StringBuilder builder = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++) builder.Append(hash[i].ToString("X2", CultureInfo.InvariantCulture));
            return builder.ToString();
        }
    }

    private static string Arg(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (String.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
        }
        return null;
    }

    private static int ArgInt(string name, int fallback)
    {
        int value;
        return Int32.TryParse(Arg(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out value) ? value : fallback;
    }

    private static float ArgFloat(string name, float fallback)
    {
        float value;
        return Single.TryParse(Arg(name), NumberStyles.Float, CultureInfo.InvariantCulture, out value) ? value : fallback;
    }
}
