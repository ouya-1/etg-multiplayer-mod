using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted, hosting, HasManualPeer;
        private static int checks;
        private static void Check(bool condition, string name)
        { checks++; if (!condition) throw new Exception("FAIL " + name); Console.WriteLine("PASS " + name); }

        private static void Fresh(string role, bool personal)
        {
            Instance = new EtgMultiplayerPlugin { sessionStarted = role == "host" || role == "client",
                hosting = role == "host" || role == "lobby", HasManualPeer = role == "client" || role == "peer" };
            GameManager.Instance = new GameManager();
            GameManager.Options = new GameOptions { CurrentFullscreenStyle = GameOptions.FullscreenStyle.BORDERLESS };
            GameManager.INVARIANT_DELTA_TIME = 0.1f;
            GameUIRoot.Instance = new GameUIRoot();
            AmmonomiconController.Instance = new AmmonomiconController();
            BraveInput.PrimaryPlayerInstance = new BraveInput(); BraveInput.SecondaryPlayerInstance = new BraveInput();
            UnityEngine.Object.created.Clear(); BraveTime.multipliers.Clear(); dfGUIManager.modal = null;
            Instance.personalPauseActive = personal;
            if (personal)
            {
                Instance.personalPausePlayer = GameManager.Instance.PrimaryPlayer;
                Instance.personalPausePlayer.locks.Add(PersonalPauseSource);
                GameUIRoot.Instance.hidden.Add(PersonalPauseSource);
                GameUIRoot.Instance.menuVisible = true;
                Instance.personalPauseNotice = new dfLabel();
            }
            GameManager.Instance.PrimaryPlayer.locks.Add("another-owner");
        }

        private static void StepBook(AmmonomiconController book, int count)
        {
            for (int index = 0; index < count; index++) { book.Step(); book.Ammonomicon.Step(); }
        }

        private static AmmonomiconController Prepare(string phase)
        {
            AmmonomiconController book = AmmonomiconController.Instance;
            if (phase == "menu") return book;
            if (phase == "queued" || phase == "confirmed")
            {
                GameManager.Instance.queued.Add(new EncounterDatabaseEntry { name = "displayed" });
                GameManager.Instance.queued.Add(new EncounterDatabaseEntry { name = "not-displayed" });
            }
            book.OpenAmmonomicon(false, false);
            if (phase == "opening") return book;
            if (phase == "bookmarks")
            {
                for (int index = 0; index < 30 && book.IsOpening; index++) book.Step();
                Check(book.Ammonomicon.routines.Count != 0, "native bookmark sequence is pending");
                return book;
            }
            StepBook(book, 35);
            if (phase == "queued" || phase == "confirmed")
            {
                Check(UnityEngine.Object.created.Count == 1 && Instance.personalBookCards.Count == 1,
                    "native queued-unlock allocation is tracked through Harmony");
                if (phase == "confirmed")
                {
                    BraveInput.PrimaryPlayerInstance.ActiveActions.pressed = true;
                    book.Step();
                    BraveInput.PrimaryPlayerInstance.ActiveActions.pressed = false;
                    Check(GameManager.Instance.confirmed.Count == 1 && GameManager.Instance.queued.Count == 1,
                        "native action confirms only the displayed card before handoff");
                }
            }
            else if (phase == "turn-next" || phase == "queued-turn")
            {
                book.TurnToNextPage("items-left", AmmonomiconPageRenderer.PageType.ITEMS_LEFT,
                    "items-right", AmmonomiconPageRenderer.PageType.ITEMS_RIGHT);
                if (phase == "queued-turn")
                    book.TurnToPreviousPage("equipment-left", AmmonomiconPageRenderer.PageType.EQUIPMENT_LEFT,
                        "equipment-right", AmmonomiconPageRenderer.PageType.EQUIPMENT_RIGHT);
            }
            else if (phase == "turn-previous")
                book.TurnToPreviousPage("items-left", AmmonomiconPageRenderer.PageType.ITEMS_LEFT,
                    "items-right", AmmonomiconPageRenderer.PageType.ITEMS_RIGHT);
            else if (phase == "closing")
            {
                book.CloseAmmonomicon();
                Check(book.IsOpen && book.IsClosing, "ordinary close still yields its authored animation");
            }
            return book;
        }

        private static void HandoffCases(bool death)
        {
            foreach (string role in new[] { "host", "client", "lobby", "peer" })
                foreach (string phase in new[] { "menu", "opening", "open", "turn-next", "turn-previous", "queued-turn", "bookmarks", "queued", "confirmed", "closing" })
                {
                    Fresh(role, true);
                    AmmonomiconController book = Prepare(phase);
                    GameManager manager = GameManager.Instance;
                    GameUIRoot root = GameUIRoot.Instance;
                    PlayerController owner = Instance.personalPausePlayer;
                    manager.PrimaryPlayer = new PlayerController(); manager.PrimaryPlayer.locks.Add("replacement-owner");
                    GameObject otherMultiplier = new GameObject(); BraveTime.multipliers.Add(otherMultiplier, 0.25f);
                    List<Coroutine> oldRoutines = new List<Coroutine>(book.routines);
                    oldRoutines.AddRange(book.Ammonomicon.routines);
                    List<AmmonomiconPageRenderer> oldPages = new List<AmmonomiconPageRenderer>(book.cache.Values);
                    GameObject[] cards = UnityEngine.Object.created.ToArray();
                    GameObject unrelated = (GameObject)UnityEngine.Object.Instantiate(new GameObject(), new Vector3(), Quaternion.identity);
                    int confirmed = manager.confirmed.Count, queued = manager.queued.Count;
                    int frame = Time.frameCount;
                    GameManager.INVARIANT_DELTA_TIME = 0f;
                    if (death) manager.DoGameOver(); else manager.ClearPerLevelData();
                    string context = role + "/" + phase + "/" + (death ? "death" : "level");
                    Check(!Instance.personalPauseActive && Instance.personalPausePlayer == null
                        && Instance.personalPauseClosedFrame == -1 && !owner.locks.Contains(PersonalPauseSource),
                        "handoff immediately retires personal state " + context);
                    Check(owner.locks.Contains("another-owner") && manager.PrimaryPlayer.locks.Contains("replacement-owner")
                        && BraveTime.multipliers[otherMultiplier] == 0.25f,
                        "handoff preserves foreign locks and multiplier " + context);
                    Check(Time.frameCount == frame && !root.menuVisible && !root.hidden.Contains(PersonalPauseSource),
                        "handoff closes personal UI without advancing a frame " + context);
                    foreach (Coroutine routine in oldRoutines)
                        Check(routine.done, "old native coroutine stopped " + context);
                    foreach (AmmonomiconPageRenderer page in oldPages)
                        Check(!page.guiManager.gameObject.activeSelf && !page.targetRenderer.enabled
                            && !page.guiManager.GetComponent<dfInputManager>().enabled
                            && Equals(page.targetRenderer.sharedMaterial.shader, "Custom/AmmonomiconPageShader"),
                            "old page input rendering and transition shader retired " + context);
                    Check(book.ImpendingLeftPageRenderer == null && book.ImpendingRightPageRenderer == null && !book.Queued,
                        "interrupted turn loses references and queued transition " + context);
                    Check(manager.confirmed.Count == confirmed && manager.queued.Count == queued,
                        "interruption does not acknowledge displayed or pending unlocks " + context);
                    foreach (GameObject card in cards)
                        Check(card.destroyed && !card.activeSelf, "owned transient card retired " + context);
                    Check(Instance.personalBookCards.Count == 0 && !unrelated.destroyed && unrelated.activeSelf,
                        "only registered cards are retired " + context);
                    if (death)
                    {
                        Check(manager.IsPaused && manager.PreventPausing && PersonalPausePreventInput(manager)
                            && BraveTime.multipliers[manager.gameObject] == 0f && root.hidden.Contains("gm_pause")
                            && root.hidden.Contains("pause") && !root.GetComponent<GameCursorController>().clipped,
                            "native pause prohibition UI and cursor survive handoff " + context);
                        Check(book.IsOpen && book.CurrentLeftPageRenderer.pageType == AmmonomiconPageRenderer.PageType.DEATH_LEFT
                            && book.CurrentRightPageRenderer.pageType == AmmonomiconPageRenderer.PageType.DEATH_RIGHT,
                            "same DoGameOver call enters native death pages " + context);
                        GameManager.INVARIANT_DELTA_TIME = 0.1f;
                        StepBook(book, 5);
                        Check(book.CurrentLeftPageRenderer.pageType == AmmonomiconPageRenderer.PageType.DEATH_LEFT,
                            "old turns cannot replace newly opened result pages " + context);
                    }
                    else
                    {
                        Check(!book.IsOpen && !book.IsOpening && !book.IsClosing && !book.IsTurningPage
                            && !book.HandlingQueuedUnlocks && !book.Ammonomicon.GuiManager.enabled
                            && !book.Ammonomicon.GuiManager.RenderCamera.enabled && book.CoreY == 0f,
                            "native close tail completes before level roots disappear " + context);
                        int writes = book.frameWrites;
                        GameManager.INVARIANT_DELTA_TIME = 0.1f;
                        StepBook(book, 35);
                        Check(book.frameWrites == writes && !book.IsOpen, "no old coroutine reopens cleared book " + context);
                        GameUIRoot.Instance = new GameUIRoot(); AmmonomiconController.Instance = book;
                        manager.queued.Clear();
                        book.OpenAmmonomicon(false, false);
                        Check(book.IsOpen && book.CurrentLeftPageRenderer.pageType == AmmonomiconPageRenderer.PageType.EQUIPMENT_LEFT,
                            "ordinary book reopens after clear " + context);
                        foreach (AmmonomiconPageRenderer page in oldPages)
                            Check(ReferenceEquals(book.cache[page.pageType], page), "page cache identity retained " + context);
                    }
                }
        }

        private static void BoundaryCases()
        {
            Fresh("offline", false);
            AmmonomiconController book = Prepare("opening");
            Coroutine opening = book.routines[0];
            GameManager.Instance.PauseRaw(true);
            Check(book.IsOpening && !opening.done, "offline PauseRaw leaves native book alone");
            Fresh("host", false);
            book = Prepare("opening");
            GameManager.Instance.ClearPerLevelData();
            Check(!book.IsOpen && !book.IsOpening, "direct Foyer book closes without personal state");
            Fresh("host", true);
            GameManager.Instance.PauseRaw(false);
            Check(GameManager.Instance.IsPaused && !GameManager.Instance.PreventPausing && !Instance.personalPauseActive,
                "real PauseRaw without prohibition still takes ownership");
            Fresh("host", true);
            GameManager.Instance.DoGameOver();
            book = AmmonomiconController.Instance;
            AmmonomiconPageRenderer deathPage = book.CurrentLeftPageRenderer;
            GameManager.Instance.PauseRaw(true);
            Check(ReferenceEquals(book.CurrentLeftPageRenderer, deathPage) && book.IsOpen,
                "subsequent native pause does not terminate result book");
            Fresh("host", false);
            AmmonomiconController.Instance = null;
            GameManager.Instance.PauseRaw(true);
            Check(!AmmonomiconController.HasInstance, "handoff never creates an absent book");
            Fresh("host", false);
            book = Prepare("open");
            book.CloseAmmonomicon();
            Check(book.IsOpen && book.IsClosing, "ordinary close is not made synchronous globally");
            StepBook(book, 20);
            Check(!book.IsOpen && !book.IsClosing, "ordinary close still completes its native animation");
        }

        private static void NativeAnimationBoundaries()
        {
            foreach (bool shortAnimation in new[] { false, true })
                foreach (float scale in new[] { 1f, 0.5f })
                {
                    Fresh("host", false);
                    AmmonomiconController book = AmmonomiconController.Instance;
                    Check(book.OpenAnimationFrames.Count > 23, "fixture supplies native short-animation frame ranges");
                    book.OpenAnimationFrames[3].frameTime = 0.15f;
                    AccessTools.Field(typeof(AmmonomiconController), "GLOBAL_ANIMATION_SCALE").SetValue(book, scale);
                    GameManager.Options.HasEverSeenAmmonomicon = shortAnimation;
                    book.OpenAmmonomicon(false, false);
                    StepBook(book, 35);
                    Check(book.IsOpen && !book.IsOpening
                        && ReferenceEquals(book.lastFrame, book.OpenAnimationFrames[book.OpenAnimationFrames.Count - 1]),
                        "native full and short opening complete with per-frame durations and scale " + shortAnimation + "/" + scale);
                }
        }

        private static void AcquirePastControl(bool savedPause)
        {
            Instance.pastSceneActive = true;
            Instance.pastSceneViewAcquired = true;
            Instance.pastSceneSavedPause = savedPause;
            Instance.pastScenePlayer = GameManager.Instance.PrimaryPlayer;
            Instance.pastScenePlayer.locks.Add(PastSceneInput);
            GameManager.Instance.RestorePreventPausingForFixture(true);
        }

        private static void VictoryHandoffCases()
        {
            foreach (string settlement in new[] { "new", "pending", "finalized" })
                foreach (string phase in new[] { "opening", "menu", "open", "turn-next", "turn-previous", "queued-turn", "bookmarks", "queued", "confirmed", "closing" })
                {
                    Fresh("client", true);
                    AmmonomiconController book = Prepare(phase);
                    GameManager manager = GameManager.Instance;
                    GameUIRoot root = GameUIRoot.Instance;
                    PlayerController owner = Instance.personalPausePlayer;
                    manager.PrimaryPlayer = new PlayerController();
                    manager.PrimaryPlayer.locks.Add("replacement-owner");
                    manager.PrimaryPlayer.locks.Add(CoopResultsInput);
                    AcquirePastControl(false);
                    Instance.settlementPending = settlement == "pending";
                    Instance.settlementFinalized = settlement == "finalized";
                    Instance.settlementVisible = Instance.panelOpen = Instance.settlementPanelRetired = true;
                    GameObject otherMultiplier = new GameObject();
                    BraveTime.multipliers.Add(otherMultiplier, 0.25f);
                    List<Coroutine> oldRoutines = new List<Coroutine>(book.routines);
                    oldRoutines.AddRange(book.Ammonomicon.routines);
                    List<AmmonomiconPageRenderer> oldPages = new List<AmmonomiconPageRenderer>(book.cache.Values);
                    EncounterDatabaseEntry[] confirmed = manager.confirmed.ToArray(), queued = manager.queued.ToArray();
                    GameObject[] cards = UnityEngine.Object.created.ToArray();
                    GameObject unrelated = (GameObject)UnityEngine.Object.Instantiate(new GameObject(), new Vector3(), Quaternion.identity);
                    int frame = Time.frameCount;
                    GameManager.INVARIANT_DELTA_TIME = 0f;
                    Instance.OpenClientPastVictoryPage();
                    string context = "client/" + phase + "/" + settlement;
                    bool resultPages = book.IsOpen && book.CurrentLeftPageRenderer != null
                        && book.CurrentLeftPageRenderer.pageType == AmmonomiconPageRenderer.PageType.DEATH_LEFT
                        && book.CurrentRightPageRenderer.pageType == AmmonomiconPageRenderer.PageType.DEATH_RIGHT;
                    Console.WriteLine("VICTORY_OBSERVATION " + context + " resultPages=" + resultPages
                        + " menu=" + root.menuVisible + " personal=" + Instance.personalPauseActive
                        + " requested=" + Instance.victorySettlementRequested
                        + " nativeOwner=" + Instance.nativeDeathPageOwnsSettlement
                        + " paused=" + manager.IsPaused + " prevent=" + manager.PreventPausing
                        + " trace=" + string.Join(",", Instance.victoryTrace.ToArray()));
                    Check(resultPages && !Instance.personalPauseActive && !root.menuVisible,
                        "client victory opens result book and closes personal menu " + context);
                    Check(Instance.clearPastCalls == 1 && !Instance.pastSceneActive && !Instance.pastSceneViewAcquired
                        && !Instance.clientVictoryPageOpening && !Instance.pastSceneApplyingControl && Instance.pastScenePlayer == null
                        && !manager.PrimaryPlayer.locks.Contains(PastSceneInput),
                        "client victory releases Past control " + context);
#if TERMINAL_COORDINATION
                    Check(Instance.clearBossDeathViewCalls == 1 && Instance.hostVictoryPublications == 0,
                        "client handoff retires death view without publishing authority " + context);
#endif
                    Check(manager.IsPaused && manager.PreventPausing && PersonalPausePreventInput(manager)
                        && Instance.victoryOpenPaused && Instance.victoryOpenPreventPausing
                        && BraveTime.multipliers[manager.gameObject] == 0f,
                        "client victory retains native pause prohibition " + context);
                    Check(Instance.rawPauseCalls == 1 && Instance.nativeVictoryOpens == 1
                        && Instance.victoryOpenAuthorized
                        && string.Join(",", Instance.victoryTrace.ToArray()) == "clear,pause,open",
                        "client victory clears then pauses then enters real OpenInternal once " + context);
                    Check(Instance.personalPausePlayer == null && Instance.personalPauseClosedFrame == -1
                        && !owner.locks.Contains(PersonalPauseSource) && !root.hidden.Contains(PersonalPauseSource)
                        && !Instance.personalPauseNotice.IsVisible && Time.frameCount == frame,
                        "client victory retires personal input and UI synchronously " + context);
                    Check(owner.locks.Contains("another-owner") && manager.PrimaryPlayer.locks.Contains("replacement-owner")
                        && !manager.PrimaryPlayer.locks.Contains(CoopResultsInput)
                        && BraveTime.multipliers[otherMultiplier] == 0.25f,
                        "client victory preserves other owners and releases only result input " + context);
                    Check(root.hidden.Contains("gm_pause") && root.hidden.Contains("pause"),
                        "client victory retains raw pause UI ownership " + context);
                    Check(Instance.victorySettlementRequested && Instance.nativeDeathPageOwnsSettlement
                        && !Instance.settlementVisible && !Instance.settlementPanelRetired && !Instance.panelOpen
                        && Instance.deathSummaryOpenReport == "native-victory"
                        && Instance.settlementPending == (settlement != "finalized")
                        && Instance.settlementFinalized == (settlement == "finalized")
                        && Instance.beginSettlementCalls == 0 && Instance.controlFreezes == 0
                        && Instance.portraitCaptures == 0 && Instance.iconCaptures == 0,
                        "client victory adopts native ownership without restarting settlement " + context);
                    foreach (Coroutine routine in oldRoutines)
                        Check(routine.done, "client victory stops old native coroutine " + context);
                    foreach (AmmonomiconPageRenderer page in oldPages)
                        Check(ReferenceEquals(book.cache[page.pageType], page) && !page.destroyed
                            && !page.guiManager.gameObject.activeSelf && !page.targetRenderer.enabled
                            && !page.guiManager.GetComponent<dfInputManager>().enabled
                            && Equals(page.targetRenderer.sharedMaterial.shader, "Custom/AmmonomiconPageShader"),
                            "client victory retires page rendering while retaining cache identity " + context);
                    Check(book.ImpendingLeftPageRenderer == null && book.ImpendingRightPageRenderer == null && !book.Queued,
                        "client victory discards old queued turn " + context);
                    foreach (GameObject card in cards)
                        Check(card.destroyed && !card.activeSelf, "client victory retires owned unlock card " + context);
                    Check(Instance.personalBookCards.Count == 0 && !unrelated.destroyed && unrelated.activeSelf
                        && manager.confirmed.Count == confirmed.Length && manager.queued.Count == queued.Length,
                        "client victory keeps unrelated objects and unlock acknowledgement counts " + context);
                    for (int index = 0; index < confirmed.Length; index++)
                        Check(ReferenceEquals(manager.confirmed[index], confirmed[index]),
                            "client victory retains previously confirmed unlock " + context);
                    for (int index = 0; index < queued.Length; index++)
                        Check(ReferenceEquals(manager.queued[index], queued[index]),
                            "client victory retains every unconfirmed unlock in order " + context);
                    AmmonomiconPageRenderer resultLeft = book.CurrentLeftPageRenderer, resultRight = book.CurrentRightPageRenderer;
                    Coroutine[] resultRoutines = book.routines.ToArray();
                    int writes = book.frameWrites, logCount = Instance.settlementLogs.Count;
                    Instance.OpenClientPastVictoryPage();
                    Check(Instance.nativeVictoryOpens == 1 && Instance.clearPastCalls == 1 && Instance.rawPauseCalls == 1
                        && ReferenceEquals(resultLeft, book.CurrentLeftPageRenderer)
                        && ReferenceEquals(resultRight, book.CurrentRightPageRenderer)
                        && book.frameWrites == writes && Instance.settlementLogs.Count == logCount
                        && book.routines.Count == resultRoutines.Length,
                        "duplicate Outcome helper neither reopens nor clears native result " + context);
                    for (int index = 0; index < resultRoutines.Length; index++)
                        Check(ReferenceEquals(resultRoutines[index], book.routines[index]) && !resultRoutines[index].done,
                            "duplicate Outcome helper preserves active native routine " + context);
                    GameManager.INVARIANT_DELTA_TIME = 0.1f;
                    StepBook(book, 5);
                    Check(ReferenceEquals(resultLeft, book.CurrentLeftPageRenderer)
                        && ReferenceEquals(resultRight, book.CurrentRightPageRenderer) && !book.Queued
                        && manager.confirmed.Count == confirmed.Length && manager.queued.Count == queued.Length,
                        "old page turns cannot reclaim result pages or acknowledge unlocks " + context);
                }
        }

        private static void VictoryBoundaryCases()
        {
            foreach (string role in new[] { "host", "offline", "lobby" })
            {
                Fresh(role, true);
                AmmonomiconController book = Prepare("opening");
                AcquirePastControl(false);
                Coroutine opening = book.routines[0];
                Instance.OpenClientPastVictoryPage();
                Check(book.IsOpening && !opening.done && Instance.personalPauseActive && GameUIRoot.Instance.menuVisible
                    && Instance.pastSceneActive && !Instance.victorySettlementRequested && !GameManager.Instance.IsPaused
                    && Instance.clearPastCalls == 0 && Instance.rawPauseCalls == 0 && Instance.nativeVictoryOpens == 0,
                    "nonclient helper leaves native and personal state unchanged " + role);
            }

            Fresh("client", true);
            AmmonomiconController occupied = Prepare("opening");
            AcquirePastControl(false);
            occupied.OpenAmmonomicon(true, true);
            Check(Instance.nativeVictoryOpens == 0 && !Instance.victorySettlementRequested
                && !Instance.nativeDeathPageOwnsSettlement && Instance.pastSceneActive,
                "real Harmony prefix rejects local Past victory before authoritative helper");
            Instance.OpenClientPastVictoryPage();
            Check(Instance.nativeVictoryOpens == 1 && Instance.victorySettlementRequested && !Instance.clientVictoryPageOpening,
                "authoritative helper enters same patched native method and resets admission flag");

            foreach (string role in new[] { "offline", "peer", "host" })
            {
                Fresh(role, false);
                AmmonomiconController.Instance.OpenAmmonomicon(true, true);
                Check(Instance.nativeVictoryOpens == 1 && Instance.victorySettlementRequested == (role == "host")
                    && Instance.beginSettlementCalls == (role == "host" ? 1 : 0)
                    && Instance.rawPauseCalls == 0 && Instance.clearPastCalls == 0,
                    "native prefix keeps actual host and no-session admission " + role);
#if TERMINAL_COORDINATION
                Check(Instance.hostVictoryPublications == (role == "host" ? 1 : 0),
                    "native prefix reaches host publisher endpoint only in session " + role);
#endif
            }

            Fresh("peer", true);
            Prepare("open");
            AcquirePastControl(false);
            Instance.OpenClientPastVictoryPage();
            Check(!Instance.sessionStarted && Instance.IsClient && Instance.nativeVictoryOpens == 1
                && Instance.victorySettlementRequested && Instance.nativeDeathPageOwnsSettlement,
                "helper admission follows actual HasManualPeer even before session starts");

            foreach (bool savedPause in new[] { false, true })
            {
                Fresh("client", false);
                Prepare("open");
                AcquirePastControl(savedPause);
                Instance.OpenClientPastVictoryPage();
                Check(Instance.nativeVictoryOpens == 1 && GameManager.Instance.PreventPausing
                    && !GameManager.Instance.PrimaryPlayer.locks.Contains(PastSceneInput)
                    && GameManager.Instance.PrimaryPlayer.locks.Contains("another-owner"),
                    "direct ordinary book without personal menu hands off savedPause=" + savedPause);
            }

            Fresh("client", true);
            AmmonomiconController requestedBook = Prepare("opening");
            AcquirePastControl(false);
            Instance.victorySettlementRequested = true;
            Instance.OpenClientPastVictoryPage();
            Check(requestedBook.IsOpening && Instance.personalPauseActive && Instance.pastSceneActive
                && Instance.rawPauseCalls == 0 && Instance.clearPastCalls == 0 && Instance.nativeVictoryOpens == 0,
                "already requested client returns before clearing or pausing");

            foreach (string settlement in new[] { "new", "pending", "finalized" })
            {
                Fresh("client", true);
                AcquirePastControl(false);
                Instance.settlementPending = settlement == "pending";
                Instance.settlementFinalized = settlement == "finalized";
                Instance.settlementVisible = true;
                AmmonomiconController.Instance = null;
                Instance.OpenClientPastVictoryPage();
                bool newSettlement = settlement == "new";
                Check(!AmmonomiconController.HasInstance && Instance.nativeVictoryOpens == 0
                    && !Instance.nativeDeathPageOwnsSettlement && Instance.settlementVisible
                    && Instance.victorySettlementRequested == newSettlement
                    && Instance.settlementPending == (settlement != "finalized")
                    && Instance.settlementFinalized == (settlement == "finalized")
                    && Instance.controlFreezes == (newSettlement ? 1 : 0)
                    && Instance.portraitCaptures == (newSettlement ? 1 : 0)
                    && Instance.iconCaptures == (newSettlement ? 1 : 0) && Instance.beginSettlementCalls == 0,
                    "absent book preserves custom settlement and existing table state " + settlement);
                Check(!Instance.personalPauseActive && !Instance.pastSceneActive && !Instance.clientVictoryPageOpening && !Instance.pastSceneApplyingControl
                    && GameManager.Instance.IsPaused && GameManager.Instance.PreventPausing
                    && Instance.clearPastCalls == 1 && Instance.rawPauseCalls == (newSettlement ? 2 : 1)
                    && GameManager.Instance.PrimaryPlayer.locks.Contains("another-owner"),
                    "absent book still completes control handoff " + settlement);
                if (newSettlement)
                {
                    Instance.OpenClientPastVictoryPage();
                    Check(Instance.clearPastCalls == 1 && Instance.rawPauseCalls == 2 && Instance.controlFreezes == 1
                        && Instance.deathSummaryOpenReport == "custom-victory",
                        "absent book duplicate keeps one custom settlement request");
                }
            }
        }

        public static int Main(string[] arguments)
        {
            try
            {
                Fresh("host", true);
                Harmony harmony = new Harmony("etgm.1357.personal-book-handoff");
                Instance.InstallPersonalBookHooks(harmony);
                harmony.Patch(AccessTools.Method(typeof(GameManager), "ClearPerLevelData"),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PersonalPauseLevelPrefix"));
                harmony.Patch(AccessTools.Method(typeof(GameUIRoot), "HidePauseMenu"),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PersonalPauseHiddenPostfix"));
                harmony.Patch(AccessTools.Method(typeof(AmmonomiconController), "OpenAmmonomicon", new[] { typeof(bool), typeof(bool) }),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CoopVictoryPagePrefix") { priority = Priority.First });
                harmony.Patch(AccessTools.Method(typeof(AmmonomiconController), "OpenInternal"),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveVictoryOpenPrefix"));
                harmony.Patch(AccessTools.Method(typeof(GameManager), "PauseRaw"),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveVictoryPausePostfix"));
                string suite = arguments.Length > 1 ? arguments[1] : "all";
                if (suite != "victory")
                {
                    NativeAnimationBoundaries(); HandoffCases(true); HandoffCases(false); BoundaryCases();
                }
                if (suite != "legacy") { VictoryHandoffCases(); VictoryBoundaryCases(); }
                Console.WriteLine("PERSONAL_BOOK_HANDOFF checks=" + checks + " failures=0 nativeUnity=false");
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error.Message.StartsWith("FAIL ") ? error.Message : "INFRA " + error);
                return error.Message.StartsWith("FAIL ") ? 1 : 2;
            }
        }
    }
}
