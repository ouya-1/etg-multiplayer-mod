using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

internal static class DelayedQuickRestartTests
{
    private static int checks;
    private static int failures;

    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) failures++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
    }

    private static EtgMultiplayerPlugin Reset(bool session, bool host, bool client, bool coordinated)
    {
        GameManager.Instance = new GameManager();
        GameManager.LastUsedPlayerPrefab = new GameObject(PlayableCharacters.Gunslinger);
        GameUIRoot.Instance = new GameUIRoot();
        GameStatsManager.Instance = new GameStatsManager();
        AmmonomiconController.Instance = new AmmonomiconController();
        Pixelator.Instance = new Pixelator();
        SaveManager.Deletes = 0;
        dfGUIManager.Modals = 0;
        RenderTexture.Releases = 0;
        AkSoundEngine.Events = 0;
        ChallengeManager.ChallengeModeType = ChallengeModeType.None;
        Input.Pressed = KeyCode.None;
        BraveInput.PrimaryPlayerInstance = new TestPlayerInput();
        BraveInput.SelectPressed = false;
        ResourceCache.Acquires = 0;
        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        plugin.Configure(session, host, client, coordinated);
        EtgMultiplayerPlugin.Instance = plugin;
        return plugin;
    }

    private static void SetMode(string mode)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.characterIdentity = mode == "eevee" ? PlayableCharacters.Eevee
            : mode.StartsWith("gunslinger", StringComparison.Ordinal) ? PlayableCharacters.Gunslinger
            : PlayableCharacters.Hunter;
        player.CharacterUsesRandomGuns = mode == "random";
        GameManager.LastUsedPlayerPrefab = new GameObject(player.characterIdentity);
        GameManager.Instance.CurrentGameMode = mode == "bossrush" ? GameManager.GameMode.BOSSRUSH
            : GameManager.GameMode.NORMAL;
        ChallengeManager.ChallengeModeType = mode.StartsWith("mega", StringComparison.Ordinal)
            ? ChallengeModeType.ChallengeMegaMode : mode.StartsWith("challenge", StringComparison.Ordinal)
            ? ChallengeModeType.ChallengeMode : ChallengeModeType.None;
        GameStatsManager.Instance.GunslingerUnlocked = mode == "gunslinger-unlocked";
        GameStatsManager.Instance.ChallengeAttempts = mode.EndsWith("veteran", StringComparison.Ordinal) ? 30f : 0f;
    }

    private static bool SameOptions(QuickRestartOptions actual, QuickRestartOptions expected)
    {
        return actual.NumMetas == expected.NumMetas && actual.GunGame == expected.GunGame
            && actual.BossRush == expected.BossRush && actual.ChallengeMode == expected.ChallengeMode;
    }

    private static bool ResultUntouched(AmmonomiconDeathPageController page, GameObject character)
    {
        return GameManager.Instance.ResultRoutineStarts == 0 && !page.DoingSomething
            && AmmonomiconController.Instance.IsOpen && AmmonomiconController.Instance.Closes == 0
            && AmmonomiconController.Instance.CurrentLeftPageRenderer.Disables == 0
            && AmmonomiconController.Instance.CurrentRightPageRenderer.Disposes == 0
            && SaveManager.Deletes == 0 && Pixelator.Instance.Fades == 0
            && Pixelator.Instance.Clears == 0 && Pixelator.Instance.DoFinalNonFadedLayer
            && RenderTexture.Releases == 0 && AkSoundEngine.Events == 0
            && GameUIRoot.Instance.CameraEnabled && GameUIRoot.Instance.ModifierPrompts == 0
            && GameStatsManager.Instance.Metas == 20f && GameStatsManager.Instance.StatWrites == 0
            && GameStatsManager.Instance.FlagReads == 0 && ResourceCache.Acquires == 0
            && GameManager.LastUsedPlayerPrefab == character && !GameManager.Instance.IsLoadingLevel;
    }

    private static void RunResultScenarios()
    {
        EtgMultiplayerPlugin plugin = Reset(true, false, true, false);
        SetMode("bossrush");
        AmmonomiconDeathPageController page = new AmmonomiconDeathPageController();
        GameObject character = GameManager.LastUsedPlayerPrefab;
        page.ClickRestart();
        Check(ResultUntouched(page, character) && plugin.Broadcasts == 0,
            "client result click stops before every native side effect");
        Check(page.RestartButton.Text == "等待主机返回集结前厅",
            "client result button describes waiting for the host");
        page.ClickRestart();
        Check(ResultUntouched(page, character), "client repeated result click keeps the book intact");
        foreach (bool controller in new[] { false, true })
        {
            plugin = Reset(true, false, true, false);
            SetMode("random");
            page = new AmmonomiconDeathPageController();
            character = GameManager.LastUsedPlayerPrefab;
            page.PressRestart(controller);
            Check(ResultUntouched(page, character) && plugin.Broadcasts == 0,
                controller ? "client controller result shortcut stops before native side effects"
                    : "client Space result shortcut stops before native side effects");
        }

        foreach (bool client in new[] { false, true })
        {
            Reset(true, !client, client, false);
            page = new AmmonomiconDeathPageController();
            page.InitializeForTest();
            Check(page.RestartButton.Text == (client ? "等待主机返回集结前厅" : "返回集结前厅"),
                client ? "result page client label describes waiting"
                    : "result page host label describes the coordinated foyer exit");
            PauseMenuController menu = new PauseMenuController();
            menu.Show();
            Check(menu.QuickRestartButton.Text == (client ? "等待主机返回集结前厅" : "返回集结前厅"),
                client ? "pause visibility client label describes waiting" : "pause visibility host label describes foyer exit");
        }

        Reset(false, false, false, false);
        page = new AmmonomiconDeathPageController();
        page.InitializeForTest();
        PauseMenuController nativeMenu = new PauseMenuController();
        nativeMenu.Show();
        Check(page.RestartButton.Text == "native restart" && nativeMenu.QuickRestartButton.Text == "native restart",
            "single-player labels remain native");

        Reset(true, false, true, true);
        page = new AmmonomiconDeathPageController();
        page.InitializeForTest();
        Check(page.RestartButton.Text == "native restart", "coordinated result label remains native");

        plugin = Reset(true, true, false, false);
        SetMode("ordinary");
        page = new AmmonomiconDeathPageController();
        page.ClickRestart();
        GameManager.Instance.AdvanceCoroutines();
        Check(plugin.Broadcasts == 1 && GameManager.Instance.QuickCalls == 1
            && GameManager.Instance.LastTarget == 0 && GameUIRoot.Instance.ModifierPrompts == 0
            && AmmonomiconController.Instance.Closes == 1 && SaveManager.Deletes == 1
            && Pixelator.Instance.Fades == 1 && !GameUIRoot.Instance.CameraEnabled,
            "ordinary host result page keeps the native exit sequence and coordinated foyer destination");

        plugin = Reset(true, true, false, false);
        SetMode("ordinary");
        GameManager.Instance.CurrentGameMode = GameManager.GameMode.SUPERBOSSRUSH;
        page = new AmmonomiconDeathPageController();
        page.ClickRestart();
        Check(GameManager.Instance.ResultRoutineStarts == 0 && SaveManager.Deletes == 0 && plugin.Broadcasts == 0,
            "native SUPERBOSSRUSH result restart remains unavailable");

        plugin = Reset(true, true, false, false);
        SetMode("ordinary");
        GameManager.Instance.SetLoading(true);
        page = new AmmonomiconDeathPageController();
        page.ClickRestart();
        Check(!page.DoingSomething && GameManager.Instance.QuickCalls == 0 && plugin.Broadcasts == 0
            && GameManager.Instance.IsLoadingLevel && Pixelator.Instance.Fades == 0,
            "host result iterator preserves the real loading gate");
    }

    private static void RunHostFeeScenario(string mode, bool resultPage)
    {
        EtgMultiplayerPlugin plugin = Reset(true, true, false, false);
        SetMode(mode);
        QuickRestartOptions nativeOptions = AmmonomiconDeathPageController.GetNumMetasToQuickRestart();
        Check(nativeOptions.NumMetas > 0, "host " + (resultPage ? "result " : "pause ") + mode + " has a real native fee");
        if (resultPage)
        {
            AmmonomiconDeathPageController page = new AmmonomiconDeathPageController();
            page.ClickRestart();
            GameManager.Instance.AdvanceCoroutines();
            if (GameUIRoot.Instance.KeepMetasIsVisible)
            {
                GameUIRoot.Instance.AnswerModifiers(true);
                GameManager.Instance.AdvanceCoroutines();
            }
        }
        else
        {
            PauseMenuController menu = new PauseMenuController();
            menu.ClickRestart();
            Check(GameUIRoot.Instance.Confirmations == 1 && GameUIRoot.Instance.LastPrompt == "#AYS_QUICKRESTART"
                && GameManager.Instance.QuickCalls == 0, "host pause " + mode + " retains ordinary confirmation");
            menu.Answer(true);
            if (GameUIRoot.Instance.KeepMetasIsVisible) menu.Answer(true);
        }
        GameManager.Instance.FinishDelay();
        Check(GameUIRoot.Instance.ModifierPrompts == 0 && GameStatsManager.Instance.Metas == 20f
            && GameStatsManager.Instance.StatWrites == 0 && GameManager.Instance.QuickCalls == 1
            && GameManager.Instance.LastTarget == 0 && plugin.Broadcasts == 1
            && SameOptions(GameManager.Instance.LastOptions, default(QuickRestartOptions)),
            "host " + (resultPage ? "result " : "pause ") + mode + " returns to foyer without a modifier payment");
    }

    private static void RunNativeFeeScenario(string mode, int fee, bool resultPage, bool keep, bool coordinated, bool absent)
    {
        EtgMultiplayerPlugin plugin = Reset(coordinated, coordinated, false, coordinated);
        SetMode(mode);
        if (absent) EtgMultiplayerPlugin.Instance = null;
        string scenario = (coordinated ? "coordinated " : absent ? "absent-plugin " : "single-player ")
            + (resultPage ? "result " : "pause ") + mode + (keep ? " keep" : " decline");
        QuickRestartOptions expected = AmmonomiconDeathPageController.GetNumMetasToQuickRestart();
        Check(expected.NumMetas == fee, scenario + " calculates the native fee");
        if (resultPage)
        {
            AmmonomiconDeathPageController page = new AmmonomiconDeathPageController();
            page.ClickRestart();
            GameManager.Instance.AdvanceCoroutines();
            Check(GameUIRoot.Instance.KeepMetasIsVisible && GameManager.Instance.QuickCalls == 0,
                scenario + " waits for native modifier choice");
            if (GameUIRoot.Instance.KeepMetasIsVisible) GameUIRoot.Instance.AnswerModifiers(keep);
            GameManager.Instance.AdvanceCoroutines();
        }
        else
        {
            PauseMenuController menu = new PauseMenuController();
            menu.ClickRestart();
            menu.Answer(true);
            Check(GameUIRoot.Instance.KeepMetasIsVisible && GameManager.Instance.QuickCalls == 0,
                scenario + " waits for native modifier choice");
            if (GameUIRoot.Instance.KeepMetasIsVisible) menu.Answer(keep);
        }
        GameManager.Instance.FinishDelay();
        Check(GameUIRoot.Instance.ModifierPrompts == 1 && GameStatsManager.Instance.Metas == (keep ? 20f - fee : 20f)
            && GameStatsManager.Instance.StatWrites == (keep ? 2 : 0)
            && GameManager.Instance.DelayedStarts == 1 && GameManager.Instance.QuickCalls == 1
            && SameOptions(GameManager.Instance.LastOptions, keep ? expected : default(QuickRestartOptions))
            && plugin.Broadcasts == 0 && GameManager.Instance.LastTarget == -1,
            scenario + " preserves native modifier payment and options");
    }

    private static void RunFeeScenarios()
    {
        string[] modes = { "bossrush", "challenge", "mega", "random", "eevee", "gunslinger", "gunslinger-unlocked",
            "challenge-veteran", "mega-veteran" };
        int[] fees = { 3, 6, 12, 6, 5, 5, 7, 1, 2 };
        for (int index = 0; index < modes.Length; index++)
            foreach (bool resultPage in new[] { false, true })
            {
                RunHostFeeScenario(modes[index], resultPage);
                RunNativeFeeScenario(modes[index], fees[index], resultPage, true, false, false);
                RunNativeFeeScenario(modes[index], fees[index], resultPage, false, false, false);
            }
        foreach (bool resultPage in new[] { false, true })
        {
            RunNativeFeeScenario("bossrush", 3, resultPage, true, true, false);
            RunNativeFeeScenario("challenge", 6, resultPage, false, true, false);
            RunNativeFeeScenario("random", 6, resultPage, true, false, true);
        }
        EtgMultiplayerPlugin plugin = Reset(true, true, false, false);
        SetMode("bossrush");
        PauseMenuController menu = new PauseMenuController();
        menu.ClickRestart();
        menu.Answer(false);
        Check(menu.Visible && plugin.Broadcasts == 0 && GameManager.Instance.QuickCalls == 0
            && GameUIRoot.Instance.ModifierPrompts == 0 && GameStatsManager.Instance.Metas == 20f,
            "host fee-bearing pause cancellation still leaves the run untouched");
        plugin = Reset(true, true, false, true);
        QuickRestartOptions relay = new QuickRestartOptions {
            GunGame = true, BossRush = true, ChallengeMode = ChallengeModeType.ChallengeMegaMode, NumMetas = 12 };
        GameManager.Instance.QuickRestart(relay);
        Check(SameOptions(GameManager.Instance.LastOptions, relay) && plugin.Broadcasts == 0,
            "coordinated direct relay keeps all supplied options");
    }

    public static int Main()
    {
        try { return RunTests(); }
        catch (Exception error)
        {
            Console.WriteLine("INFRA " + error);
            return 2;
        }
    }

    private static int RunTests()
    {
        Harmony harmony = new Harmony("etgm.tests.delayed-quick-restart");
        new EtgMultiplayerPlugin().InstallRestartTestHooks(harmony);

        EtgMultiplayerPlugin plugin = Reset(true, true, false, false);
        GameManager.Instance.DelayedQuickRestart(0.05f);
        GameManager.Instance.FinishDelay();
        Check(plugin.Broadcasts == 1 && GameManager.Instance.QuickCalls == 1,
            "host delayed entry reaches coordinated restart before loading");
        Check(GameManager.Instance.DelayedStarts == 0 && GameManager.Instance.LastTarget == 0,
            "host skips native delay and targets foyer");
        Check(GameManager.Instance.CoordinatedAtQuick && !plugin.Coordinated &&
            !plugin.SessionStarted && GameManager.Instance.TargetQuickRestartLevel == -1,
            "real foyer entry scopes coordinated bypass and restores target");
        Check(plugin.SubsystemResets == 255, "foyer resets all eight subsystem owners");

        plugin = Reset(true, true, false, false);
        GameManager.Instance.SetLoading(true);
        GameManager.Instance.DelayedQuickRestart(0.05f);
        GameManager.Instance.QuickRestart();
        Check(plugin.Broadcasts == 0 && GameManager.Instance.QuickCalls == 0 &&
            GameManager.Instance.DelayedStarts == 0 && GameManager.Instance.IsLoadingLevel,
            "real loading gate refuses both host restart entries without clearing loading");

        plugin = Reset(true, false, false, false);
        GameManager.Instance.DelayedQuickRestart(0.05f);
        Check(plugin.Broadcasts == 0 && GameManager.Instance.QuickCalls == 0 &&
            !GameManager.Instance.IsLoadingLevel, "non-host cannot coordinate a restart");

        plugin = Reset(true, false, true, false);
        GameManager.Instance.DelayedQuickRestart(0.05f);
        GameManager.Instance.QuickRestart();
        Check(plugin.Broadcasts == 0 && GameManager.Instance.QuickCalls == 0 &&
            GameManager.Instance.DelayedStarts == 0 && !GameManager.Instance.IsLoadingLevel,
            "client direct entries stop before native loading");

        plugin = Reset(false, false, false, false);
        GameManager.Instance.DelayedQuickRestart(0.05f, new QuickRestartOptions { NumMetas = 3 });
        Check(GameManager.Instance.DelayedStarts == 1 && GameManager.Instance.IsLoadingLevel &&
            GameManager.Instance.QuickCalls == 0, "single player preserves original loading-before-delay order");
        GameManager.Instance.FinishDelay();
        Check(GameManager.Instance.QuickCalls == 1 && GameManager.Instance.LastOptions.NumMetas == 3 &&
            plugin.Broadcasts == 0, "single player preserves native delayed restart options");

        plugin = Reset(false, false, false, false);
        EtgMultiplayerPlugin.Instance = null;
        GameManager.Instance.DelayedQuickRestart(0.05f);
        GameManager.Instance.FinishDelay();
        Check(GameManager.Instance.QuickCalls == 1, "absent plugin preserves native delayed restart");

        plugin = Reset(true, false, true, true);
        GameManager.Instance.DelayedQuickRestart(0.05f, new QuickRestartOptions { NumMetas = 2 });
        GameManager.Instance.FinishDelay();
        Check(GameManager.Instance.DelayedStarts == 1 && GameManager.Instance.QuickCalls == 1 &&
            GameManager.Instance.LastOptions.NumMetas == 2 && plugin.Broadcasts == 0,
            "coordinated delayed call bypasses both prefixes");

        plugin = Reset(true, false, true, false);
        GameManager.Instance.IsPaused = true;
        plugin.RunFoyerRestart();
        Check(GameManager.Instance.QuickCalls == 1 && GameManager.Instance.CoordinatedAtQuick &&
            GameManager.Instance.LastTarget == 0 && !GameManager.Instance.IsPaused,
            "received coordinated foyer entry retains native quick restart and unpause");

        plugin = Reset(true, true, false, false);
        GameManager.Instance.QuickRestart();
        Check(plugin.Broadcasts == 1 && GameManager.Instance.QuickCalls == 1 &&
            GameManager.Instance.CoordinatedAtQuick, "existing direct host restart still coordinates once");

        plugin = Reset(true, false, true, false);
        PauseMenuController menu = new PauseMenuController();
        GameObject originalCharacter = GameManager.LastUsedPlayerPrefab;
        menu.ClickRestart();
        Check(menu.CoroutineStarts == 0 && GameUIRoot.Instance.Confirmations == 0 && menu.Visible,
            "client menu stops before native confirmation and menu hiding");
        Check(menu.QuickRestartButton.Text == "等待主机返回集结前厅",
            "client sees host-only permission on original restart control");
        Check(GameManager.LastUsedPlayerPrefab == originalCharacter && ResourceCache.Acquires == 0 &&
            GameStatsManager.Instance.FlagReads == 0 && GameUIRoot.Instance.CameraEnabled &&
            !GameStatsManager.Instance.isChump && !GameManager.Instance.IsLoadingLevel,
            "client leaves character modifiers HUD stats and loading untouched");
        menu.ClickRestart();
        Check(GameUIRoot.Instance.Confirmations == 0 && plugin.Broadcasts == 0,
            "repeated denied click does not open another confirmation or send restart");

        plugin = Reset(true, true, false, false);
        menu = new PauseMenuController();
        menu.ClickRestart();
        Check(GameUIRoot.Instance.Confirmations == 1 && GameUIRoot.Instance.LastPrompt == "#AYS_QUICKRESTART" &&
            !menu.Visible && plugin.Broadcasts == 0 && GameManager.Instance.QuickCalls == 0,
            "host retains original confirmation before any restart");
        menu.Answer(false);
        Check(menu.Visible && menu.QuickRestartButton.FocusCalls == 1 &&
            menu.QuickRestartButton.Text == "返回集结前厅" && GameUIRoot.Instance.CameraEnabled &&
            !GameManager.Instance.IsLoadingLevel && plugin.Broadcasts == 0,
            "host cancellation restores native menu with no restart");

        plugin = Reset(true, true, false, false);
        menu = new PauseMenuController();
        menu.ClickRestart();
        menu.Answer(true);
        Check(GameUIRoot.Instance.Confirmations == 1 && plugin.Broadcasts == 1 &&
            GameManager.Instance.DelayedStarts == 0 && GameManager.Instance.QuickCalls == 1 &&
            GameManager.Instance.LastTarget == 0, "host accepted menu path reaches foyer before native delay");
        Check(ResourceCache.Acquires == 1 && !GameUIRoot.Instance.CameraEnabled &&
            GameStatsManager.Instance.isChump, "host original character and HUD operations remain in native order");

        plugin = Reset(false, false, false, false);
        SetMode("ordinary");
        menu = new PauseMenuController();
        menu.ClickRestart();
        menu.Answer(true);
        GameManager.Instance.FinishDelay();
        Check(GameUIRoot.Instance.Confirmations == 1 && GameManager.Instance.DelayedStarts == 1 &&
            GameManager.Instance.QuickCalls == 1 && plugin.Broadcasts == 0,
            "single player menu retains native confirmation and delayed restart");

        plugin = Reset(true, false, true, true);
        menu = new PauseMenuController();
        menu.ClickRestart();
        Check(GameUIRoot.Instance.Confirmations == 1 && menu.QuickRestartButton.Text == "native restart",
            "coordinated menu bypass retains original confirmation");

        RunResultScenarios();
        RunFeeScenarios();

        // Above: the native SUPER button restriction in isolation. Below: the full exit installer.
        plugin.InstallExitTestHooks(harmony);
        foreach (bool client in new[] { false, true })
        {
            plugin = Reset(true, !client, client, false);
            GameManager.Instance.CurrentGameMode = GameManager.GameMode.SUPERBOSSRUSH;
            if (client) plugin.RunFoyerRestart();
            else GameManager.Instance.DelayedQuickRestart(0.05f);
            Check(plugin.BookCleanups == 1 && GameManager.Instance.QuickCalls == 1
                && GameManager.Instance.LastTarget == 0 && GameManager.Instance.ModeAtQuick == GameManager.GameMode.NORMAL,
                (client ? "client" : "host") + " coordinated foyer restart dispatches book cleanup and clears SUPER before reload");
        }
        foreach (int target in new[] { -1, 2 })
        {
            plugin = Reset(true, false, true, true);
            GameManager.Instance.TargetQuickRestartLevel = target;
            GameManager.Instance.CurrentGameMode = GameManager.GameMode.SUPERBOSSRUSH;
            GameManager.Instance.QuickRestart();
            Check(plugin.BookCleanups == 0 && GameManager.Instance.QuickCalls == 1
                && GameManager.Instance.ModeAtQuick == GameManager.GameMode.SUPERBOSSRUSH,
                "coordinated target " + target + " keeps SUPER and skips foyer cleanup");
        }
        plugin = Reset(true, true, false, false);
        GameManager.Instance.CurrentGameMode = GameManager.GameMode.SUPERBOSSRUSH;
        new AmmonomiconDeathPageController().ClickRestart();
        Check(plugin.BookCleanups == 1 && plugin.Broadcasts == 1 && GameManager.Instance.QuickCalls == 1
            && GameManager.Instance.LastTarget == 0 && GameManager.Instance.ModeAtQuick == GameManager.GameMode.NORMAL,
            "host SUPER result button cleans once through the coordinated restart");
        plugin = Reset(true, true, false, false);
        GameManager.Instance.SetLoading(true);
        GameManager.Instance.CurrentGameMode = GameManager.GameMode.SUPERBOSSRUSH;
        new AmmonomiconDeathPageController().ClickRestart();
        Check(plugin.BookCleanups == 0 && plugin.Broadcasts == 0 && GameManager.Instance.QuickCalls == 0,
            "refused host SUPER return does not clear the current book");
        plugin = Reset(true, false, true, false);
        plugin.RunFoyerRestart();
        Check(plugin.BookCleanups == 1 && GameManager.Instance.QuickCalls == 1 && GameManager.Instance.LastTarget == 0
            && GameManager.Instance.ModeAtQuick == GameManager.GameMode.NORMAL,
            "ordinary coordinated return still dispatches book cleanup");
        plugin = Reset(false, false, false, false);
        GameManager.Instance.TargetQuickRestartLevel = 0;
        GameManager.Instance.CurrentGameMode = GameManager.GameMode.SUPERBOSSRUSH;
        GameManager.Instance.QuickRestart();
        Check(plugin.BookCleanups == 0 && GameManager.Instance.QuickCalls == 1
            && GameManager.Instance.ModeAtQuick == GameManager.GameMode.SUPERBOSSRUSH,
            "single player quick restart keeps native mode and does not dispatch multiplayer cleanup");

        Console.WriteLine("DELAYED_QUICK_RESTART checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool hosting, sessionStarted;
        private uint sessionEpoch;
        private int hostFloorCounter, myFloor;
        private bool pendingStartSeen, hasPendingRoomSeal, gunslingerRelayPending;
        private float followLoadTimer, startLoadTimer;
        public int Broadcasts;
        public bool Coordinated { get { return coordinatedRestart; } }
        public bool SessionStarted { get { return sessionStarted; } }

        public void Configure(bool session, bool host, bool client, bool coordinated)
        {
            sessionStarted = session;
            hosting = host;
            HasManualPeer = client;
            coordinatedRestart = coordinated;
        }

        // These scenarios have no stored hearts; book cleanup is observed at its dispatch boundary.
        private void ResetHeartStorageSession() { }
        public int BookCleanups;
        private void CloseAmmonomiconForFoyerExit() { BookCleanups++; }
        private void LeaveMultiplayerToMainMenu() { throw new NotSupportedException(); }
        public void InstallExitTestHooks(Harmony harmony) { InstallResultExitHooks(harmony); }
        public void RunFoyerRestart() { EnterFoyerRestart(); }
        private byte[] BuildPacket(byte type, int slot, Vector3 position) { return new byte[8]; }
        private void BroadcastPacket(byte[] packet) { Broadcasts++; }
        private bool NormalLichParadoxReached { get { return false; } }
        private void ReleaseRecoveryProtection() { }
        public int SubsystemResets;
        private object crestConversation;
        private void ClearHostChestCarries() { SubsystemResets |= 1; }
        private void CloseCrestConversation(object conversation) { SubsystemResets |= 2; }
        private void TickNpcResponses(bool force) { if (force) SubsystemResets |= 4; }
        private void TickNpcConversationLocks(bool force) { if (force) SubsystemResets |= 8; }
        private void ResetNpcContributions() { SubsystemResets |= 16; }
        private void ResetNpcGunActions() { SubsystemResets |= 32; }
        private void ResetNpcShopRecovery() { SubsystemResets |= 64; }
        private void ResetNpcWinchesterGames() { SubsystemResets |= 128; }
        private void ResetCoopSession() { }
        private void ResetSequentialPastQueue() { }
        private void ResetCombatSession() { }
        private void ClearEnemies() { }
        private void ResetFloorDescriptors() { }
        private void ResetRoomCapacityState() { }
        private void RetireFoyerLobby() { }
        private void RetireFoyerRecovery() { }
        private static void LogBoth(string message) { }
    }
}

public partial class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public static GameObject LastUsedPlayerPrefab;
    public const float INVARIANT_DELTA_TIME = 0.02f;
    private bool m_loadingLevel;
    private IEnumerator delay;
    private readonly List<IEnumerator> routines = new List<IEnumerator>();
    public bool IsLoadingLevel { get { return m_loadingLevel; } }
    public bool IsPaused, IsFoyer;
    public PlayerController PrimaryPlayer = new PlayerController { characterIdentity = PlayableCharacters.Gunslinger };
    public int TargetQuickRestartLevel = -1;
    public int DelayedStarts, ResultRoutineStarts, QuickCalls, LastTarget;
    public enum GameMode { NORMAL, BOSSRUSH, SUPERBOSSRUSH }
    public GameMode CurrentGameMode, ModeAtQuick;
    public PlayerController[] AllPlayers { get { return new[] { PrimaryPlayer }; } }
    public bool CoordinatedAtQuick;
    public QuickRestartOptions LastOptions;
    public Dungeon Dungeon = new Dungeon();

    public void SetLoading(bool value) { m_loadingLevel = value; }
    public void ForceUnpause() { IsPaused = false; }

    public void StartCoroutine(IEnumerator routine)
    {
        if (routine.GetType().Name.IndexOf("DelayedQuickRestart_CR", StringComparison.Ordinal) >= 0)
        {
            DelayedStarts++;
            delay = routine.MoveNext() ? routine : null;
        }
        else
        {
            ResultRoutineStarts++;
            if (routine.MoveNext()) routines.Add(routine);
        }
    }

    public void AdvanceCoroutines()
    {
        foreach (IEnumerator routine in routines.ToArray())
            if (!routine.MoveNext()) routines.Remove(routine);
    }

    public void FinishDelay()
    {
        int remaining = 100;
        while (delay != null && remaining-- > 0)
            if (!delay.MoveNext()) delay = null;
        if (delay != null) throw new InvalidOperationException("Delay did not finish");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void QuickRestart(QuickRestartOptions options = default(QuickRestartOptions))
    {
        QuickCalls++;
        ModeAtQuick = CurrentGameMode;
        m_loadingLevel = true;
        LastTarget = TargetQuickRestartLevel;
        LastOptions = options;
        CoordinatedAtQuick = EtgMultiplayerPlugin.Instance != null && EtgMultiplayerPlugin.Instance.Coordinated;
    }
}

public partial class PauseMenuController
{
    public dfButton QuickRestartButton = new dfButton();
    public bool Visible = true;
    public int CoroutineStarts;
    private IEnumerator pending;

    public void ClickRestart()
    {
        typeof(PauseMenuController).GetMethod("DoQuickRestart", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(this, new object[] { QuickRestartButton, new dfMouseEventArgs() });
    }

    private void StartCoroutine(IEnumerator routine)
    {
        CoroutineStarts++;
        pending = routine.MoveNext() ? routine : null;
    }

    public void Answer(bool answer)
    {
        if (GameUIRoot.Instance.KeepMetasIsVisible) GameUIRoot.Instance.AnswerModifiers(answer);
        else GameUIRoot.Instance.AnswerConfirmation(answer);
        if (pending != null && !pending.MoveNext()) pending = null;
    }

    public void Show() { ToggleVisibility(true); }

    private void ToggleVisibility(bool value)
    {
        Visible = value;
        OnVisibilityChanged(null, value);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void OnVisibilityChanged(dfControl control, bool value)
    {
        if (value) QuickRestartButton.Text = "native restart";
    }
}

public partial class AmmonomiconDeathPageController : MonoBehaviour
{
    private dfButton quickRestartButton = new dfButton();
    private dfButton mainMenuButton = new dfButton();
    private bool m_doingSomething;
    private RenderTexture m_temporaryPhotoTex = new RenderTexture();
    private Vector4 m_cachedUVRescale;
    private dfTextureSprite photoSprite = new dfTextureSprite();
    public bool isRightPage, isVictoryPage = true;
    public bool DoingSomething { get { return m_doingSomething; } }
    public dfButton RestartButton { get { return quickRestartButton; } }

    public void ClickRestart() { DoQuickRestart(quickRestartButton, new dfMouseEventArgs()); }
    public void InitializeForTest() { InitializeLeftPage(); }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void InitializeLeftPage() { quickRestartButton.Text = "native restart"; }

    public void PressRestart(bool controller)
    {
        BraveInput.PrimaryPlayerInstance.Keyboard = !controller;
        BraveInput.SelectPressed = controller;
        Input.Pressed = controller ? KeyCode.None : KeyCode.Space;
        Update();
        BraveInput.SelectPressed = false;
        Input.Pressed = KeyCode.None;
    }

    private void DoMainMenu(dfControl control, dfMouseEventArgs mouseEvent)
    {
        throw new NotSupportedException("Main-menu exit is outside the restart fixture.");
    }
}

public class AmmonomiconController
{
    public static AmmonomiconController Instance;
    public bool IsOpen = true, IsOpening, IsClosing, HandlingQueuedUnlocks;
    public int Closes;
    public AmmonomiconPageRenderer CurrentLeftPageRenderer = new AmmonomiconPageRenderer();
    public AmmonomiconPageRenderer CurrentRightPageRenderer = new AmmonomiconPageRenderer();
    public void CloseAmmonomicon() { Closes++; IsOpen = false; }
    public static implicit operator bool(AmmonomiconController controller) { return controller != null; }
}

public class AmmonomiconPageRenderer
{
    public int Disables, Disposes;
    public void Disable() { Disables++; }
    public void Dispose() { Disposes++; }
}

public class Pixelator
{
    public static Pixelator Instance;
    public int Clears, Fades;
    public bool DoFinalNonFadedLayer = true;
    public void ClearCachedFrame() { Clears++; }
    public void FadeToBlack(float duration) { Fades++; }
}

public static class SaveManager
{
    public static int Deletes;
    public static void DeleteCurrentSlotMidGameSave() { Deletes++; }
}

public static class AkSoundEngine
{
    public static int Events;
    public static void PostEvent(string name, GameObject source) { Events++; }
}

public class TestPlayerInput
{
    public bool Keyboard = true;
    public bool IsKeyboardAndMouse() { return Keyboard; }
}

public static class BraveInput
{
    public static TestPlayerInput PrimaryPlayerInstance;
    public static bool SelectPressed;
    public static bool WasSelectPressed() { return SelectPressed; }
    public static bool WasCancelPressed() { return false; }
}

public class dfControl
{
    public string Text = "native restart";
    public bool IsVisible = true;
    public Transform transform = new Transform();
    public void PerformLayout() { }
    public string getLocalizedValue(string key) { return key; }
}
public class dfMouseEventArgs { public void Use() { } }
public class dfButton : dfControl
{
    public int FocusCalls;
    public bool HasFocus, Enabled = true;
    private UIKeyControls keys = new UIKeyControls();
    public event Action<dfControl, dfMouseEventArgs> Click;
    public void Focus() { FocusCalls++; HasFocus = true; }
    public void Disable() { Enabled = false; }
    public void ModifyLocalizedText(string text) { Text = text; }
    public string ForceGetLocalizedValue(string key) { return key; }
    public TComponent GetComponent<TComponent>() where TComponent : class { return keys as TComponent; }
    public void Press()
    {
        if (Enabled && Click != null) Click(this, new dfMouseEventArgs());
    }
}
public class dfLabel : dfControl { public bool IsLocalized; }
public class dfPanel : dfControl
{
    public readonly dfButton Yes = new dfButton(), No = new dfButton();
    public dfPanel()
    {
        transform.Children.Add("AreYouSurePanelBGSlicedSprite", new Transform(new dfControl()));
        transform.Children.Add("YesButton", new Transform(Yes));
        transform.Children.Add("NoButton", new Transform(No));
        transform.Children.Add("TopLabel", new Transform(new dfLabel()));
    }
    public void BringToFront() { }
}
public class dfGUIManager
{
    public static int Modals;
    public dfPanel Panel;
    public object AddPrefab(GameObject prefab)
    {
        GameUIRoot.Instance.ModifierPrompts++;
        Panel = new dfPanel();
        return Panel;
    }
    public static void PushModal(dfControl control) { Modals++; }
    public static void PopModal() { Modals--; }
}
public class UIKeyControls { public dfControl up; }
public class dfTextureSprite { public Material RenderMaterial = new Material(); }
public struct QuickRestartOptions
{
    public int NumMetas;
    public bool GunGame, BossRush;
    public ChallengeModeType ChallengeMode;
}
public enum PlayableCharacters { Hunter, Gunslinger, Eevee }
public enum GungeonFlags { GUNSLINGER_UNLOCKED }
public enum TrackedStats { META_CURRENCY, CHALLENGE_MODE_ATTEMPTS }
public enum ChallengeModeType { None, ChallengeMode, ChallengeMegaMode }
public static class ChallengeManager
{
    public static ChallengeModeType ChallengeModeType;
    public static bool CHALLENGE_MODE_ACTIVE { get { return ChallengeModeType != global::ChallengeModeType.None; } }
}
public class PlayerController
{
    public PlayableCharacters characterIdentity;
    public bool CharacterUsesRandomGuns;
    public static implicit operator bool(PlayerController player) { return player != null; }
}
public static class CharacterSelectController
{
    public static string GetCharacterPathFromQuickStart() { return "PlayerQuickStart"; }
}
public class GameStatsManager
{
    public static GameStatsManager Instance;
    public bool isChump, GunslingerUnlocked;
    public float Metas = 20f, ChallengeAttempts;
    public int FlagReads, StatWrites;
    public bool GetFlag(GungeonFlags flag) { FlagReads++; return GunslingerUnlocked; }
    public float GetPlayerStatValue(TrackedStats stat) { return stat == TrackedStats.META_CURRENCY ? Metas : ChallengeAttempts; }
    public void ClearStatValueGlobal(TrackedStats stat) { StatWrites++; Metas = 0f; }
    public void SetStat(TrackedStats stat, float value) { StatWrites++; Metas = value; }
}
public static class ResourceCache
{
    public static int Acquires;
    public static object Acquire(string path) { Acquires++; return new GameObject(PlayableCharacters.Eevee); }
}
public partial class GameUIRoot
{
    public static GameUIRoot Instance;
    public int Confirmations, ModifierPrompts;
    public string LastPrompt;
    private bool m_hasSelectedAreYouSureOption, m_AreYouSureSelection;
    private dfGUIManager m_manager = new dfGUIManager();
    public bool KeepMetasIsVisible;
    public bool CameraEnabled = true;
    public void DoAreYouSure(string prompt) { Confirmations++; LastPrompt = prompt; m_hasSelectedAreYouSureOption = false; }
    public bool HasSelectedAreYouSureOption() { return m_hasSelectedAreYouSureOption; }
    public bool GetAreYouSureOption() { return m_AreYouSureSelection; }
    public void AnswerConfirmation(bool answer) { m_hasSelectedAreYouSureOption = true; m_AreYouSureSelection = answer; }
    public void AnswerModifiers(bool answer)
    {
        if (m_manager.Panel == null) throw new InvalidOperationException("No native modifier confirmation exists.");
        (answer ? m_manager.Panel.Yes : m_manager.Panel.No).Press();
    }
    private void StartCoroutine(IEnumerator routine) { routine.MoveNext(); }
    private IEnumerator DelayedCenterControl(dfControl control) { yield break; }
    public void ToggleUICamera(bool enable) { CameraEnabled = enable; }
}
public class Dungeon
{
    public TileIndices tileIndices = new TileIndices();
    public static implicit operator bool(Dungeon dungeon) { return dungeon != null; }
}
public class TileIndices { public GlobalDungeonData.ValidTilesets tilesetId; }
public static class GlobalDungeonData { public enum ValidTilesets { CASTLEGEON } }

namespace UnityEngine
{
    public struct Vector3 { public static readonly Vector3 zero = new Vector3(); }
    public struct Vector4 { }
    public enum KeyCode { None, Escape, Space }
    public static class Input
    {
        public static KeyCode Pressed;
        public static bool GetKeyDown(KeyCode key) { return Pressed == key; }
    }
    public static class Time { public static float unscaledTime; }
    public class MonoBehaviour { public GameObject gameObject = new GameObject(PlayableCharacters.Hunter); }
    public class Material { public void SetVector(string name, Vector4 vector) { } }
    public class RenderTexture
    {
        public static int Releases;
        public static void ReleaseTemporary(RenderTexture texture) { Releases++; }
        public static implicit operator bool(RenderTexture texture) { return texture != null; }
    }
    public class Transform
    {
        public readonly Dictionary<string, Transform> Children = new Dictionary<string, Transform>();
        private object component;
        public Transform() { }
        public Transform(object value) { component = value; }
        public Transform Find(string name) { return Children[name]; }
        public TComponent GetComponent<TComponent>() where TComponent : class { return component as TComponent; }
    }
    public class GameObject
    {
        private readonly PlayerController player;
        public GameObject(PlayableCharacters identity) { player = new PlayerController { characterIdentity = identity }; }
        public TComponent GetComponent<TComponent>() where TComponent : class { return player as TComponent; }
        public static implicit operator bool(GameObject value) { return value != null; }
    }
}

public static class BraveResources
{
    public static object Load(string name) { return new GameObject(PlayableCharacters.Hunter); }
}
