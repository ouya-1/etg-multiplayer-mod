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
            GameStatsManager.Instance = new GameStatsManager();
            GameManager.IsBossIntro = false; GameManager.INVARIANT_DELTA_TIME = 0.02f;
            GameUIRoot.Instance = new GameUIRoot(); BraveInput.instance = new BraveInput();
            GameUIRoot.Instance.PauseMenuPanel.GetComponent<PauseMenuController>().FixtureBindPanel(GameUIRoot.Instance.PauseMenuPanel);
            Minimap.Instance = new Minimap();
            dfGUIManager.modals.Clear(); dfGUIManager.pushes = dfGUIManager.pops = 0;
            BraveTime.multipliers.Clear(); BraveTime.registrations = BraveTime.clears = 0;
            AmmonomiconController.Instance = new AmmonomiconController(); Pixelator.Instance = new Pixelator();
            FoyerInfoPanelController.IsTransitioning = false;
            Foyer.DoMainMenu = Foyer.IsCurrentlyPlayingCharacterSelect = false;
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
            GameUIRoot.Instance.PauseMenuPanel.GetComponent<PauseMenuController>().FixtureReturnToGame();
            Check(Instance.personalPauseActive && !GameUIRoot.Instance.menuVisible,
                "native return handler transpiled by real Harmony defers personal input release");
            int updates = GameStatsManager.Instance.sessionReads;
            GameManager.Instance.FixtureInvariantUpdate();
            Check(GameStatsManager.Instance.sessionReads == updates && Instance.personalPauseActive,
                "same-frame invariant update cannot clear menu input lock");
            Time.frameCount++; GameManager.Instance.FixtureInvariantUpdate();
            Check(!Instance.personalPauseActive && GameStatsManager.Instance.sessionReads == updates + 1,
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
            GameUIRoot.Instance.PauseMenuPanel.GetComponent<PauseMenuController>().FixtureReturnToGame();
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
        private static void PressMenuInput(string action)
        {
            GungeonActions actions = BraveInput.instance.ActiveActions;
            InputAction input = action == "Equipment" ? actions.EquipmentMenuAction
                : action == "Pause" ? actions.PauseAction : actions.CancelAction;
            Time.frameCount++;
            input.pressed = true;
            GameManager.Instance.FixtureInvariantUpdate();
            input.pressed = false;
        }
        private static MinimapUIController SelectedMinimap(EncounterTrackable target)
        {
            MinimapUIController minimap = new MinimapUIController { m_selectedDockItemIndex = 0 };
            minimap.SelectedDockItems.Add(new DockItem { Second = new PassiveItem { encounterTrackable = target } });
            return minimap;
        }
        private static void CheckMenuClosed(string role, string name)
        {
            Check(!GameUIRoot.Instance.menuVisible && !GameManager.Instance.IsPaused
                && !AmmonomiconController.Instance.IsOpen, name);
            Time.frameCount++; GameManager.Instance.FixtureInvariantUpdate();
            Check(!Instance.personalPauseActive && !GameManager.Instance.PrimaryPlayer.locks.Contains(PersonalPauseSource)
                && GameManager.Instance.unpauses == (role == "offline" ? 1 : 0),
                "native return releases the local menu without changing pause ownership " + role);
        }
        private static void RejectedPauseBestiaryPaths(string scenario)
        {
            foreach (string role in new[] { "host", "client", "lobby", "peer" })
                foreach (string entry in new[] { "equipment", "minimap" })
                {
                    if (scenario != "all" && scenario != entry + "-floor") continue;
                    Fresh(role); Instance.hostFloorLoading = true;
                    EncounterTrackable target = new EncounterTrackable();
                    MinimapUIController minimap = SelectedMinimap(target);
                    if (entry == "equipment") PressMenuInput("Equipment");
                    else minimap.InfoSelectedItem();
                    AmmonomiconController book = AmmonomiconController.Instance;
                    Check(!GameManager.Instance.IsLoadingLevel && !book.IsOpen && book.opens == 0 && book.targetOpens == 0,
                        "host floor barrier blocks native " + entry + (entry == "minimap" ? " target" : "")
                        + " bestiary after rejected pause " + role);
                    Check(!Instance.personalPauseActive && !GameManager.Instance.IsPaused && GameManager.Instance.pauses == 0
                        && !GameUIRoot.Instance.menuVisible && dfGUIManager.GetModalControl() == null
                        && !GameManager.Instance.PrimaryPlayer.locks.Contains(PersonalPauseSource),
                        "rejected native bestiary path leaves no orphan modal or input lock " + role + "/" + entry);
                    Instance.hostFloorLoading = false;
                    if (entry == "equipment") PressMenuInput("Equipment");
                    else minimap.InfoSelectedItem();
                    Check(book.IsOpen && Instance.personalPauseActive && !GameManager.Instance.IsPaused
                        && (entry == "equipment" ? book.opens == 1 : book.targetOpens == 1 && book.target == target),
                        "the same native entry opens after the local floor barrier clears " + role + "/" + entry);
                    PressMenuInput("Pause");
                    Check(!book.IsOpen && GameUIRoot.Instance.menuVisible && Instance.personalPauseActive,
                        "recovered bestiary returns to its personal pause menu " + role + "/" + entry);
                    PressMenuInput("Pause");
                    CheckMenuClosed(role, "recovered native bestiary returns to gameplay " + role + "/" + entry);
                }
        }
        private static void BestiaryEntryAdmission()
        {
            foreach (string role in new[] { "host", "client", "lobby", "peer", "offline" })
                foreach (string entry in new[] { "button", "target" })
                    foreach (string state in new[] { "none", "personal", "world", "local", "floor" })
                    {
                        Fresh(role);
                        GameManager manager = GameManager.Instance;
                        GameUIRoot root = GameUIRoot.Instance;
                        PauseMenuController menu = root.PauseMenuPanel.GetComponent<PauseMenuController>();
                        if (state == "world") { manager.m_paused = true; root.ShowPauseMenu(); }
                        else if (state != "none") manager.Pause();
                        if (state == "local") manager.IsLoadingLevel = true;
                        if (state == "floor") Instance.hostFloorLoading = true;
                        bool visible = root.menuVisible;
                        dfControl modal = dfGUIManager.GetModalControl();
                        int pops = dfGUIManager.pops;
                        EncounterTrackable target = new EncounterTrackable();
                        if (entry == "button") menu.DoShowBestiary(null, null);
                        else menu.DoShowBestiaryToTarget(target);
                        AmmonomiconController book = AmmonomiconController.Instance;
                        string label = role + "/" + entry + "/" + state;
                        if (role == "offline" || state == "personal" || state == "world")
                        {
                            Check(book.IsOpen && !root.menuVisible && dfGUIManager.GetModalControl() == null
                                && (entry == "button" ? book.opens == 1 : book.targetOpens == 1 && book.target == target),
                                "native bestiary admits the existing pause context " + label);
                            Check(manager.IsPaused == (state == "world" || role == "offline" && state != "none"),
                                "bestiary opening preserves world pause ownership " + label);
                        }
                        else
                        {
                            Check(!book.IsOpen && book.opens == 0 && book.targetOpens == 0,
                                state == "none" ? "network bestiary requires an active pause context " + role + "/" + entry
                                : "loading blocks bestiary with an active personal menu " + label);
                            Check(root.menuVisible == visible && dfGUIManager.GetModalControl() == modal && dfGUIManager.pops == pops,
                                "rejected bestiary handler preserves the existing panel and modal " + label);
                        }
                    }
        }
        private static void UploadFreePauseExit()
        {
            foreach (string role in new[] { "host", "client", "offline" })
                foreach (string back in new[] { "Pause", "Cancel" })
                {
                    Fresh(role); PressMenuInput("Pause");
                    PressMenuInput(back);
                    CheckMenuClosed(role, "upload-free native pause exits to gameplay " + role + "/" + back);
                }
        }
        private static void NativeSubmenuReturns()
        {
            foreach (string role in new[] { "host", "client", "offline" })
                foreach (string back in new[] { "Pause", "Cancel" })
                {
                    Fresh(role); PressMenuInput("Pause");
                    GameUIRoot root = GameUIRoot.Instance;
                    PauseMenuController menu = root.PauseMenuPanel.GetComponent<PauseMenuController>();
                    GameObject element = new GameObject();
                    menu.AdditionalMenuElementsToClear.Add(element);
                    menu.ToggleVisibility(false);
                    dfGUIManager.PushModal(new dfPanel());
                    PressMenuInput(back);
                    Check(root.menuVisible && menu.reverts == 1 && element.destroyed
                        && menu.AdditionalMenuElementsToClear.Count == 0 && GameManager.Instance.unpauses == 0
                        && GameManager.Instance.IsPaused == (role == "offline"),
                        "native additional submenu reverts without unpausing " + role + "/" + back);
                    Check(dfGUIManager.GetModalControl() == root.PauseMenuPanel && menu.ReturnToGameButton.focuses == 1
                        && menu.materialReveals == (back == "Pause" ? 2 : 1) && !root.HasOpenPauseSubmenu(),
                        "native submenu return restores focus material and modal " + role + "/" + back);
                    PressMenuInput(back);
                    CheckMenuClosed(role, "real additional submenu needs exactly two back actions " + role + "/" + back);
                    foreach (string submenu in new[] { "preoptions", "options", "bindings", "confirm", "metas" })
                    {
                        Fresh(role); PressMenuInput("Pause");
                        root = GameUIRoot.Instance;
                        menu = root.PauseMenuPanel.GetComponent<PauseMenuController>();
                        if (submenu == "preoptions") menu.FixtureShowOptions();
                        if (submenu == "options" || submenu == "bindings") menu.OptionsMenu.IsVisible = true;
                        if (submenu == "bindings") menu.OptionsMenu.ModalKeyBindingDialog.IsVisible = true;
                        if (submenu == "confirm") root.AreYouSurePanel.IsVisible = true;
                        if (submenu == "metas") root.KeepMetasIsVisible = true;
                        PressMenuInput(back);
                        Check(GameManager.Instance.unpauses == 0 && GameManager.Instance.IsPaused == (role == "offline")
                            && (role == "offline" || Instance.personalPauseActive)
                            && menu.reverts == (submenu == "preoptions" ? 1 : 0)
                            && menu.OptionsMenu.closeRequests == (submenu == "options" ? 1 : 0),
                            "native options and modal back dispatch remains intact " + role + "/" + back + "/" + submenu);
                        if (submenu == "preoptions")
                        {
                            Check(root.menuVisible && !menu.OptionsMenu.PreOptionsMenu.IsVisible,
                                "native preoptions back restores pause rows " + role + "/" + back);
                            PressMenuInput(back);
                            CheckMenuClosed(role, "preoptions returns to gameplay on the next back action " + role + "/" + back);
                        }
                    }
                }
        }
        private static void BestiaryReturnPaths()
        {
            foreach (string role in new[] { "host", "client", "offline" })
                foreach (string entry in new[] { "button", "equipment", "minimap" })
                    foreach (string back in new[] { "Pause", "Cancel" })
                    {
                        Fresh(role);
                        GameUIRoot root = GameUIRoot.Instance;
                        PauseMenuController menu = root.PauseMenuPanel.GetComponent<PauseMenuController>();
                        EncounterTrackable target = new EncounterTrackable();
                        if (entry == "button") { PressMenuInput("Pause"); menu.DoShowBestiary(null, null); }
                        else if (entry == "equipment") PressMenuInput("Equipment");
                        else SelectedMinimap(target).InfoSelectedItem();
                        AmmonomiconController book = AmmonomiconController.Instance;
                        string label = role + "/" + entry + "/" + back;
                        Check(book.IsOpen && !root.menuVisible && dfGUIManager.GetModalControl() == null
                            && (entry != "minimap" || book.target == target),
                            "native bestiary entry hides pause rows and preserves selected target " + label);
                        PressMenuInput(back);
                        Check(!book.IsOpen && book.closes == 1 && root.menuVisible && menu.reverts == 1
                            && dfGUIManager.GetModalControl() == root.PauseMenuPanel && GameManager.Instance.unpauses == 0
                            && GameManager.Instance.IsPaused == (role == "offline")
                            && (role == "offline" || Instance.personalPauseActive),
                            "first native back returns bestiary to its pause menu " + label);
                        PressMenuInput(back);
                        CheckMenuClosed(role, "second native back returns bestiary flow to gameplay " + label);
                    }
        }
        private static void BestiaryNativeTransitions()
        {
            string[][] transitions = {
                new[] { "Pause", "opening", "blocked" }, new[] { "Pause", "closing", "blocked" },
                new[] { "Pause", "turning", "blocked" }, new[] { "Pause", "bookmark", "menu" },
                new[] { "Cancel", "opening", "opening-menu" }, new[] { "Cancel", "closing", "closing-game" },
                new[] { "Cancel", "turning", "blocked" }, new[] { "Cancel", "bookmark", "focus" },
                new[] { "Equipment", "opening", "blocked" }, new[] { "Equipment", "closing", "blocked" },
                new[] { "Equipment", "turning", "game" }, new[] { "Equipment", "bookmark", "game" }
            };
            foreach (string role in new[] { "host", "client", "offline" })
                foreach (string[] transition in transitions)
                {
                    Fresh(role); PressMenuInput("Equipment");
                    AmmonomiconController book = AmmonomiconController.Instance;
                    GameUIRoot root = GameUIRoot.Instance;
                    PauseMenuController menu = root.PauseMenuPanel.GetComponent<PauseMenuController>();
                    book.IsOpening = transition[1] == "opening";
                    book.IsClosing = transition[1] == "closing";
                    book.IsTurningPage = transition[1] == "turning";
                    book.BookmarkHasFocus = transition[1] != "bookmark";
                    PressMenuInput(transition[0]);
                    string label = role + "/" + string.Join("/", transition);
                    if (transition[2] == "blocked")
                        Check(book.IsOpen && book.closes == 0 && menu.reverts == 0 && !root.menuVisible
                            && GameManager.Instance.unpauses == 0,
                            "native animation input gate remains unchanged " + label);
                    else if (transition[2] == "focus")
                    {
                        Check(book.IsOpen && book.BookmarkHasFocus && book.bookmarkReturns == 1
                            && book.closes == 0 && menu.reverts == 0 && GameManager.Instance.unpauses == 0,
                            "native Cancel returns bookmark focus before closing the book " + label);
                        PressMenuInput("Cancel");
                        Check(!book.IsOpen && root.menuVisible && menu.reverts == 1,
                            "next Cancel closes the focused book to its pause menu " + role);
                        PressMenuInput("Cancel");
                        CheckMenuClosed(role, "bookmark Cancel sequence eventually returns to gameplay " + role);
                    }
                    else if (transition[2] == "opening-menu")
                        Check(book.IsOpen && book.closes == 0 && root.menuVisible && menu.reverts == 1
                            && GameManager.Instance.unpauses == 0,
                            "native Cancel returns menu while the opening book rejects close " + label);
                    else if (transition[2] == "closing-game")
                    {
                        Check(book.IsOpen && book.closes == 0 && menu.reverts == 0,
                            "native closing book ignores the additional close request " + label);
                        Check(!root.menuVisible && !GameManager.Instance.IsPaused,
                            "native closing Cancel exits its pause context " + label);
                        Time.frameCount++; GameManager.Instance.FixtureInvariantUpdate();
                        Check(!Instance.personalPauseActive
                            && !GameManager.Instance.PrimaryPlayer.locks.Contains(PersonalPauseSource)
                            && GameManager.Instance.unpauses == (role == "offline" ? 1 : 0),
                            "native closing Cancel releases only its menu lock " + label);
                    }
                    else if (transition[2] == "menu")
                        Check(!book.IsOpen && book.closes == 1 && root.menuVisible && menu.reverts == 1
                            && GameManager.Instance.unpauses == 0 && dfGUIManager.GetModalControl() == root.PauseMenuPanel,
                            "native input-specific animation or bookmark path returns to menu " + label);
                    else
                    {
                        Check(menu.reverts == (transition[0] == "Equipment" ? 1 : 0) && book.closes == 1,
                            "native Equipment or closing Cancel retains its authored return path " + label);
                        CheckMenuClosed(role, "native input-specific book close returns to gameplay " + label);
                    }
                }
            foreach (string role in new[] { "host", "client", "offline" })
                foreach (string animation in new[] { "opening", "closing" })
                    foreach (string entry in new[] { "button", "target" })
                    {
                        Fresh(role); PressMenuInput("Pause");
                        AmmonomiconController book = AmmonomiconController.Instance;
                        book.IsOpening = animation == "opening"; book.IsClosing = animation == "closing";
                        PauseMenuController menu = GameUIRoot.Instance.PauseMenuPanel.GetComponent<PauseMenuController>();
                        EncounterTrackable target = new EncounterTrackable();
                        if (entry == "button") menu.DoShowBestiary(null, null);
                        else menu.DoShowBestiaryToTarget(target);
                        Check(entry == "button"
                            ? !book.IsOpen && GameUIRoot.Instance.menuVisible && dfGUIManager.pops == 0
                            : book.IsOpen == (animation != "opening")
                                && book.target == (animation == "opening" ? null : target)
                                && !GameUIRoot.Instance.menuVisible && dfGUIManager.pops == 1,
                            "native bestiary handlers retain their distinct animation behavior " + role + "/" + animation + "/" + entry);
                    }
        }
        private static void UploadRowRebuildCharacterization()
        {
            Fresh("offline"); PressMenuInput("Pause");
            PauseMenuController menu = GameUIRoot.Instance.PauseMenuPanel.GetComponent<PauseMenuController>();
            for (int frame = 0; frame < 3; frame++)
            {
                GameObject rebuiltRow = new GameObject();
                menu.AdditionalMenuElementsToClear.Add(rebuiltRow);
                PressMenuInput("Pause");
                Check(GameManager.Instance.IsPaused && GameManager.Instance.unpauses == 0 && GameUIRoot.Instance.menuVisible
                    && menu.reverts == frame + 1 && rebuiltRow.destroyed && menu.AdditionalMenuElementsToClear.Count == 0,
                    "supplied rebuilt upload row reproduces offline native Revert on every Esc frame " + frame);
            }
            PressMenuInput("Pause");
            CheckMenuClosed("offline", "removing the rebuilt upload row restores offline native pause exit");
        }
        private static void NativeLoadingAndMinimapSelection()
        {
            foreach (string role in new[] { "host", "client" })
                foreach (string entry in new[] { "equipment", "minimap", "return-button" })
                {
                    Fresh(role);
                    if (entry == "return-button") PressMenuInput("Pause");
                    GameManager.Instance.IsLoadingLevel = true;
                    if (entry == "equipment") PressMenuInput("Equipment");
                    else if (entry == "minimap") SelectedMinimap(new EncounterTrackable()).InfoSelectedItem();
                    else GameUIRoot.Instance.PauseMenuPanel.GetComponent<PauseMenuController>().FixtureReturnToGame();
                    Check(!AmmonomiconController.Instance.IsOpen && GameManager.Instance.pauses == 0
                        && GameManager.Instance.unpauses == 0 && GameUIRoot.Instance.menuVisible == (entry == "return-button")
                        && Instance.personalPauseActive == (entry == "return-button"),
                        "native loading preserves input early return and return-button behavior " + role + "/" + entry);
                }
            foreach (string role in new[] { "host", "client", "offline" })
                foreach (string selection in new[] { "absent", "outside", "null", "suppressed" })
                {
                    Fresh(role);
                    EncounterTrackable target = selection == "null" ? null : new EncounterTrackable();
                    MinimapUIController minimap = SelectedMinimap(target);
                    if (selection == "absent") minimap.m_selectedDockItemIndex = -1;
                    if (selection == "outside") minimap.m_selectedDockItemIndex = 1;
                    if (selection == "suppressed") target.journalData.SuppressInAmmonomicon = true;
                    minimap.InfoSelectedItem();
                    Check(!AmmonomiconController.Instance.IsOpen && Minimap.Instance.toggles == 0
                        && GameManager.Instance.pauses == 0 && !Instance.personalPauseActive,
                        "native minimap ignores an ineligible selected item " + role + "/" + selection);
                }
        }
        public static int Main(string[] arguments)
        {
            try
            {
                Fresh("host"); Harmony harmony = new Harmony("etgm.1265.personal-menu");
                var queuedMoveNext = AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(AmmonomiconController), "HandleQueuedUnlocks_CR"));
                bool hasBookOwner = false;
                foreach (var field in queuedMoveNext.DeclaringType.GetFields(System.Reflection.BindingFlags.Instance
                    | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
                    if (field.FieldType == typeof(AmmonomiconController)) hasBookOwner = true;
                Check(hasBookOwner, "native queued-unlock iterator retains its book owner for product Harmony installation");
                Instance.InstallPersonalGunSelectHooks(harmony); Instance.InstallPersonalPauseHooks(harmony);
                string scenario = arguments.Length == 0 ? "all" : arguments[0];
                if (scenario == "all")
                {
                    FoyerMenus(); OfflinePause(); WheelMenus(); WheelOpeningMenu(); WheelNavigation(); WheelExitPaths(); LoadingPause();
                    OpenedMenuDuringLevelClear();
                    Console.WriteLine("LEGACY_PERSONAL_MENU_INPUT checks=" + checks + " failures=0");
                    UploadFreePauseExit();
                }
                RejectedPauseBestiaryPaths(scenario);
                if (scenario == "all")
                {
                    BestiaryEntryAdmission(); NativeSubmenuReturns(); BestiaryReturnPaths();
                    BestiaryNativeTransitions(); UploadRowRebuildCharacterization(); NativeLoadingAndMinimapSelection();
                }
                Console.WriteLine("UNVERIFIABLE floor readiness: no network ready exchange or peer barrier executes in this fixture.");
                Console.WriteLine("PERSONAL_MENU_INPUT checks=" + checks + " failures=0 boundary=NATIVE_MENU_METHODS_ENGINE_ENDPOINTS window=NOT_USED");
                return 0;
            }
            catch (Exception error)
            { Console.Error.WriteLine(error.Message.StartsWith("FAIL ") ? error.Message : "INFRA " + error); return error.Message.StartsWith("FAIL ") ? 1 : 2; }
        }
    }
}
