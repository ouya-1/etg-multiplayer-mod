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
                hosting = role == "host" || role == "lobby", HasManualPeer = role == "peer" };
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

        public static int Main(string[] arguments)
        {
            try
            {
                Fresh("host", true);
                Harmony harmony = new Harmony("etgm.1270.personal-book-handoff");
                Instance.InstallPersonalBookHooks(harmony);
                harmony.Patch(AccessTools.Method(typeof(GameManager), "ClearPerLevelData"),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PersonalPauseLevelPrefix"));
                harmony.Patch(AccessTools.Method(typeof(GameUIRoot), "HidePauseMenu"),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PersonalPauseHiddenPostfix"));
                NativeAnimationBoundaries(); HandoffCases(true); HandoffCases(false); BoundaryCases();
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
