using System;
using System.Collections;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted, hosting, HasManualPeer, hostFloorLoading;
        private dfButton diagnosticRow;
        private int notices;
        private static void LogBoth(string text) { }
        private static dfButton FirstFontedPauseRow(PauseMenuController menu, dfButton source) { return source; }
        private static float ApplyNetworkMenuTextScale(float scale) { return scale; }
        private static void SetLayerRecursive(dfControl control, int layer) { }
        private static string MenuText(string english, string chinese) { return english; }
        private void SetSteamNotice(string text, float duration) { notices++; }
        private static int checks;
        private static void Check(bool condition, string name)
        { checks++; if (!condition) throw new Exception("FAIL " + name); Console.WriteLine("PASS " + name); }
        private static EtgMultiplayerPlugin Fresh(string role)
        {
            Instance = new EtgMultiplayerPlugin { sessionStarted = role == "host" || role == "client",
                hosting = role == "host" || role == "lobby", HasManualPeer = role == "peer" };
            GameManager.Instance = new GameManager(); GameManager.Options = new GameOptions();
            GameManager.IsBossIntro = false; GameManager.INVARIANT_DELTA_TIME = 0.02f;
            GameUIRoot.Instance = new GameUIRoot(); BraveInput.instance = new BraveInput();
            BraveTime.multipliers.Clear(); BraveTime.registrations = BraveTime.clears = 0;
            AmmonomiconController.Instance = new AmmonomiconController(); Pixelator.Instance = new Pixelator();
            FoyerInfoPanelController.IsTransitioning = false;
            Input.key = Input.mouse = false; Input.reads = 0; Input.mousePosition = new Vector3();
            Time.frameCount = 1;
            return Instance;
        }
        private static IEnumerator StartFoyer(Foyer foyer)
        {
            GameManager.Instance.PrimaryPlayer = null;
            IEnumerator routine = foyer.FixtureSelect();
            Check(routine.MoveNext() && routine.MoveNext() && routine.MoveNext() && routine.Current is WaitForSeconds,
                "native foyer setup reaches authored quarter-second wait");
            return routine;
        }
        private static void ClosePersonalMenu()
        {
            GameUIRoot.Instance.PauseMenuPanel.GetComponent<PauseMenuController>().DoReturnToGame();
            Check(Instance.personalPauseActive && !GameUIRoot.Instance.menuVisible,
                "return-call shell transpiled by real Harmony defers personal input release");
            int updates = GameManager.Instance.updates;
            GameManager.Instance.InvariantUpdate();
            Check(GameManager.Instance.updates == updates && Instance.personalPauseActive,
                "same-frame invariant update cannot clear menu input lock");
            Time.frameCount++; GameManager.Instance.InvariantUpdate();
            Check(!Instance.personalPauseActive && GameManager.Instance.updates == updates + 1,
                "next-frame real input prefix releases only personal menu state");
        }
        private static void FoyerMenus()
        {
            foreach (string role in new[] { "host", "client", "lobby", "peer" })
            {
                Fresh(role); Foyer foyer = new Foyer(); IEnumerator routine = StartFoyer(foyer);
                GungeonActions actions = BraveInput.instance.ActiveActions;
                actions.SelectRight.pressed = actions.MenuSelectAction.pressed = true;
                GameManager.Instance.Pause();
                Check(Instance.personalPauseActive && !GameManager.Instance.IsPaused && GameManager.Instance.pauses == 0,
                    "network menu leaves native world pause untouched " + role);
                for (int frame = 0; frame < 3; frame++)
                {
                    Check(routine.MoveNext(), "foyer remains pending behind personal menu " + role);
                    Check(actions.SelectRight.reads == 0 && actions.MenuSelectAction.reads == 0 && Input.reads == 0
                        && foyer.selected == 0 && !foyer.flags[0].overhead,
                        "personal menu blocks native foyer navigation and confirmation " + role);
                }
                actions.SelectRight.pressed = actions.MenuSelectAction.pressed = false;
                ClosePersonalMenu();
                actions.MenuSelectAction.pressed = true;
                Check(routine.MoveNext() && foyer.selected == 0 && foyer.flags[0].selectionsChecked == 1,
                    "native pauseMenuWasJustOpen suppresses first confirmation after closing " + role);
                actions.MenuSelectAction.pressed = false;
                Check(routine.MoveNext() && foyer.selected == 0, "released confirmation keeps native foyer pending " + role);
                actions.MenuSelectAction.pressed = true;
                Check(routine.MoveNext() && foyer.selected == 1,
                    "native foyer confirmation resumes after closing frame " + role);
                actions.MenuSelectAction.pressed = false;
                Check(!routine.MoveNext(), "native foyer exits after selected callback " + role);
            }
        }
        private static void OfflinePause()
        {
            Fresh("offline"); Foyer foyer = new Foyer(); IEnumerator routine = StartFoyer(foyer);
            GungeonActions actions = BraveInput.instance.ActiveActions;
            actions.MenuSelectAction.pressed = true;
            GameManager.Instance.Pause();
            Check(GameManager.Instance.IsPaused && GameManager.Instance.pauses == 1 && !Instance.personalPauseActive,
                "offline pause still reaches native pause endpoint");
            routine.MoveNext();
            Check(actions.MenuSelectAction.reads == 0 && foyer.selected == 0,
                "world pause blocks native foyer input without a personal menu");
            actions.MenuSelectAction.pressed = false;
            GameUIRoot.Instance.PauseMenuPanel.GetComponent<PauseMenuController>().DoReturnToGame();
            Check(!GameManager.Instance.IsPaused && GameManager.Instance.unpauses == 1,
                "offline return button retains native unpause");
            actions.MenuSelectAction.pressed = true;
            routine.MoveNext(); Check(foyer.selected == 0, "offline native closing-frame confirmation remains suppressed");
            actions.MenuSelectAction.pressed = false;
            routine.MoveNext();
            actions.MenuSelectAction.pressed = true;
            routine.MoveNext(); Check(foyer.selected == 1, "offline selection resumes after native pause");
            actions.MenuSelectAction.pressed = false;
        }
        private static IEnumerator StartWheel(PlayerController player)
        {
            BraveInput.instance.ActiveActions.GunQuickEquipAction.pressed = true;
            IEnumerator routine = GameUIRoot.Instance.FixtureWheel(player);
            Check(routine.MoveNext() && GameUIRoot.Instance.MetalGearActive && player.locks.Contains("metal gear"),
                "native wheel starts with its own input lock");
            Check(routine.MoveNext(), "native wheel finishes unfolding and polls navigation");
            return routine;
        }
        private static void CompleteWheel(IEnumerator routine)
        {
            Check(!routine.MoveNext() && GameUIRoot.Instance.ammoControllers[0].GunAmmoCountLabel.IsVisible,
                "native wheel completes final folding yield and restores ammo label");
        }
        private static void WheelMenus()
        {
            foreach (string role in new[] { "host", "client" })
            {
                Fresh(role); PlayerController player = GameManager.Instance.PrimaryPlayer;
                player.SetInputOverride("etgm-reconnect"); player.SetInputOverride("etgm-results");
                GameObject unrelated = new GameObject(); BraveTime.RegisterTimeScaleMultiplier(0.7f, unrelated);
                IEnumerator routine = StartWheel(player);
                GungeonActions actions = BraveInput.instance.ActiveActions;
                int navReads = actions.GunDownAction.reads;
                actions.GunDownAction.pressed = true;
                GameManager.Instance.Pause();
                Check(routine.MoveNext(), "native wheel yields final folding on personal menu open " + role);
                Check(!GameUIRoot.Instance.MetalGearActive && actions.GunDownAction.reads == navReads
                    && player.changes == 0 && player.quickEquips == 0,
                    "personal menu exits native wheel before background navigation " + role);
                Check(!player.locks.Contains("metal gear") && player.locks.Contains(PersonalPauseSource)
                    && player.locks.Contains("etgm-reconnect") && player.locks.Contains("etgm-results"),
                    "wheel cleanup preserves personal recovery and results locks " + role);
                Check(Instance.personalGunSelectSources.Count == 0 && BraveTime.registrations == 1 && BraveTime.clears == 0
                    && BraveTime.multipliers.ContainsKey(unrelated), "network wheel pairs local time ownership without touching other multipliers " + role);
                Check(GameUIRoot.Instance.menuVisible && Instance.personalPauseActive && Instance.personalPauseClosedFrame == -1,
                    "wheel folding yield keeps personal menu open " + role);
                CompleteWheel(routine);
                Check(GameUIRoot.Instance.menuVisible && Instance.personalPauseActive && Instance.personalPauseClosedFrame == -1,
                    "completed wheel leaves personal menu open until explicit close " + role);
                actions.GunDownAction.pressed = actions.GunQuickEquipAction.pressed = false;
                ClosePersonalMenu();
                Check(player.locks.Count == 2 && player.locks.Contains("etgm-reconnect") && player.locks.Contains("etgm-results")
                    && BraveInput.instance.flushes == 1, "menu release preserves independent gameplay locks " + role);
                IEnumerator reopened = StartWheel(player);
                BraveInput.instance.ActiveActions.GunQuickEquipAction.pressed = false;
                reopened.MoveNext(); CompleteWheel(reopened);
                Check(player.locks.Count == 2, "wheel can reopen and close after personal menu releases " + role);
            }
        }
        private static void WheelOpeningMenu()
        {
            foreach (string role in new[] { "host", "client" })
                foreach (bool shortTap in new[] { false, true })
                {
                    Fresh(role); PlayerController player = GameManager.Instance.PrimaryPlayer;
                    GungeonActions actions = BraveInput.instance.ActiveActions;
                    actions.GunQuickEquipAction.pressed = true;
                    IEnumerator routine = GameUIRoot.Instance.FixtureWheel(player);
                    Check(routine.MoveNext() && GameUIRoot.Instance.MetalGearActive,
                        "native wheel pauses inside first unfolding yield " + role + "/" + shortTap);
                    GameManager.Instance.Pause(); actions.GunDownAction.pressed = true;
                    if (shortTap) GameManager.INVARIANT_DELTA_TIME = 0;
                    Check(routine.MoveNext() && player.changes == 0,
                        "first unfolding continuation does not commit a gun selection " + role + "/" + shortTap);
                    Check(routine.MoveNext() && !GameUIRoot.Instance.MetalGearActive && player.changes == 0
                        && player.cachedGuns == 0 && player.quickEquips == (shortTap ? 1 : 0)
                        && !player.locks.Contains("metal gear") && player.locks.Contains(PersonalPauseSource),
                        "menu input during unfolding leaves final selection unchanged and preserves native quick equip " + role + "/" + shortTap);
                    Check(BraveTime.registrations == 0 && BraveTime.clears == 0 && Instance.personalGunSelectSources.Count == 0,
                        "unfolding exit pairs local wheel multiplier ownership " + role + "/" + shortTap);
                    Check(GameUIRoot.Instance.menuVisible && Instance.personalPauseActive && Instance.personalPauseClosedFrame == -1,
                        "unfolding exit keeps personal menu open during final folding " + role + "/" + shortTap);
                    CompleteWheel(routine);
                    Check(GameUIRoot.Instance.menuVisible && Instance.personalPauseActive && Instance.personalPauseClosedFrame == -1,
                        "completed unfolding exit leaves personal menu open until explicit close " + role + "/" + shortTap);
                    actions.GunDownAction.pressed = actions.GunQuickEquipAction.pressed = false;
                    ClosePersonalMenu();
                }
        }
        private static void WheelNavigation()
        {
            foreach (string role in new[] { "host", "client", "offline" })
                foreach (string navigation in new[] { "up", "down", "dpad", "stick" })
                {
                    Fresh(role); PlayerController player = GameManager.Instance.PrimaryPlayer;
                    BraveInput input = BraveInput.instance;
                    input.ActiveActions.GunQuickEquipAction.pressed = true;
                    IEnumerator routine = GameUIRoot.Instance.FixtureWheel(player); routine.MoveNext();
                    if (navigation == "up") input.ActiveActions.GunUpAction.pressed = true;
                    else if (navigation == "down") input.ActiveActions.GunDownAction.pressed = true;
                    else
                    {
                        input.keyboard = false; input.ActiveActions.Device = new InputDevice();
                        if (navigation == "dpad") input.ActiveActions.Device.DPadRight.pressed = true;
                    }
                    routine.MoveNext();
                    if (navigation == "stick") { input.ActiveActions.Device.LeftStickDown.raw = 1f; routine.MoveNext(); }
                    input.ActiveActions.GunUpAction.pressed = input.ActiveActions.GunDownAction.pressed = false;
                    if (input.ActiveActions.Device != null) input.ActiveActions.Device.DPadRight.pressed = false;
                    routine.MoveNext();
                    if (input.ActiveActions.Device != null) input.ActiveActions.Device.LeftStickDown.raw = 0f;
                    input.ActiveActions.GunQuickEquipAction.pressed = false;
                    Check(routine.MoveNext() && player.changes == 1 && player.cachedGuns == 1
                        && player.shift == (navigation == "up" || navigation == "stick" ? -1 : 1)
                        && GameUIRoot.Instance.ammoControllers[0].SuppressNextGunFlip,
                        "native wheel navigation commits selected gun " + role + "/" + navigation);
                    Check(!player.locks.Contains("metal gear") && player.quickEquips == 0 && GameUIRoot.Instance.GunventoryFolded,
                        "native selected-gun cleanup clears only wheel lock " + role + "/" + navigation);
                    Check(BraveTime.registrations == (role == "offline" ? 1 : 0)
                        && BraveTime.clears == (role == "offline" ? 1 : 0)
                        && BraveTime.multipliers.Count == 0 && Instance.personalGunSelectSources.Count == 0,
                        "wheel register and clear remain paired " + role + "/" + navigation);
                    CompleteWheel(routine);
                }
        }
        private static void WheelExitPaths()
        {
            foreach (string reason in new[] { "release", "world-pause", "boss", "loading", "short-tap", "flipping" })
            {
                Fresh("offline"); PlayerController player = GameManager.Instance.PrimaryPlayer;
                GungeonActions actions = BraveInput.instance.ActiveActions;
                actions.GunQuickEquipAction.pressed = reason != "flipping";
                GameUIRoot.Instance.ammoControllers[0].IsFlipping = reason == "flipping";
                IEnumerator routine = GameUIRoot.Instance.FixtureWheel(player);
                if (reason == "flipping")
                {
                    Check(!routine.MoveNext() && player.quickEquips == 1 && player.locks.Count == 0 && BraveTime.registrations == 0,
                        "native flipping short tap quick-equips before wheel setup");
                    continue;
                }
                routine.MoveNext(); routine.MoveNext();
                if (reason == "short-tap") GameManager.INVARIANT_DELTA_TIME = 0;
                if (reason == "world-pause") GameManager.Instance.m_paused = true;
                else if (reason == "boss") GameManager.IsBossIntro = true;
                else if (reason == "loading") GameManager.Instance.IsLoadingLevel = true;
                else actions.GunQuickEquipAction.pressed = false;
                routine.MoveNext();
                Check(!GameUIRoot.Instance.MetalGearActive && !player.locks.Contains("metal gear")
                    && BraveTime.clears == 1 && BraveTime.multipliers.Count == 0 && player.changes == 0,
                    "native wheel exit condition reaches paired cleanup " + reason);
                Check(player.quickEquips == (reason == "short-tap" ? 1 : 0), "native short-tap threshold remains unchanged " + reason);
                CompleteWheel(routine);
                actions.GunQuickEquipAction.pressed = false;
            }
            Fresh("host"); PlayerController primary = GameManager.Instance.PrimaryPlayer;
            IEnumerator active = StartWheel(primary); Instance.sessionStarted = false;
            BraveInput.instance.ActiveActions.GunQuickEquipAction.pressed = false; active.MoveNext(); CompleteWheel(active);
            Check(BraveTime.clears == 0 && Instance.personalGunSelectSources.Count == 0,
                "network-owned wheel cleanup remains local after session ends");
        }
        private static void LoadingPause()
        {
            foreach (string role in new[] { "host", "client" })
            {
                Fresh(role); PlayerController player = GameManager.Instance.PrimaryPlayer;
                GameManager.Instance.IsLoadingLevel = true;
                GameManager.Instance.Pause();
                Check(!Instance.personalPauseActive && !GameManager.Instance.IsPaused
                    && GameManager.Instance.pauses == 0 && !GameUIRoot.Instance.menuVisible
                    && !player.locks.Contains(PersonalPauseSource),
                    "loading rejects personal pause before menu or input lock " + role);
                GameManager.Instance.IsLoadingLevel = false;
                GameManager.Instance.Pause();
                Check(Instance.personalPauseActive && !GameManager.Instance.IsPaused
                    && GameManager.Instance.pauses == 0 && GameUIRoot.Instance.menuVisible
                    && player.locks.Contains(PersonalPauseSource),
                    "loaded world still opens personal pause " + role);
                ClosePersonalMenu();
            }
            Fresh("host"); Instance.hostFloorLoading = true;
            GameManager.Instance.Pause();
            Check(!Instance.personalPauseActive && !GameManager.Instance.IsPaused && GameManager.Instance.pauses == 0,
                "host floor barrier rejects personal pause");
        }
        private static void OpenedMenuDuringLevelClear()
        {
            foreach (string role in new[] { "host", "client" })
            {
                Fresh(role); PlayerController player = GameManager.Instance.PrimaryPlayer;
                GameManager.Instance.Pause();
                GameUIRoot root = GameUIRoot.Instance;
                Check(Instance.personalPauseActive && root.menuVisible && root.PauseMenuPanel.IsVisible
                    && root.PauseMenuPanel.IsInteractive && player.locks.Contains(PersonalPauseSource),
                    "loaded world opens personal pause before level clear " + role);
                GameManager.Instance.IsLoadingLevel = true;
                GameManager.Instance.ClearPerLevelData();
                Check(!root.PauseMenuPanel.IsVisible && !root.PauseMenuPanel.IsInteractive,
                    "level clear closes the personal pause panel before the UI root is released " + role);
                Check(!Instance.personalPauseActive && !player.locks.Contains(PersonalPauseSource),
                    "level clear releases the personal input lock " + role);
                GameUIRoot.Instance = root;
                GameManager.Instance.IsLoadingLevel = false;
                GameManager.Instance.Pause();
                Check(Instance.personalPauseActive && GameUIRoot.Instance.menuVisible,
                    "the next loaded floor can still open personal pause " + role);
                ClosePersonalMenu();
            }
        }
        public static int Main()
        {
            try
            {
                Fresh("host"); Harmony harmony = new Harmony("etgm.1083.personal-menu");
                Instance.InstallPersonalGunSelectHooks(harmony); Instance.InstallPersonalPauseHooks(harmony);
                FoyerMenus(); OfflinePause(); WheelMenus(); WheelOpeningMenu(); WheelNavigation(); WheelExitPaths(); LoadingPause();
                OpenedMenuDuringLevelClear();
                Console.WriteLine("PERSONAL_MENU_INPUT checks=" + checks + " failures=0 boundary=NATIVE_COROUTINES_ENGINE_ENDPOINTS");
                return 0;
            }
            catch (Exception error)
            { Console.Error.WriteLine(error.Message.StartsWith("FAIL ") ? error.Message : "INFRA " + error); return error.Message.StartsWith("FAIL ") ? 1 : 2; }
        }
    }
}
