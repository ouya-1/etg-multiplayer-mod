using System;
using System.Collections;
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
        ResourceCache.Acquires = 0;
        AmmonomiconDeathPageController.Queries = 0;
        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        plugin.Configure(session, host, client, coordinated);
        EtgMultiplayerPlugin.Instance = plugin;
        return plugin;
    }

    public static int Main()
    {
        Harmony harmony = new Harmony("etgm.tests.delayed-quick-restart");
        EtgMultiplayerPlugin.InstallRestartTestHooks(harmony);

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
        Check(menu.QuickRestartButton.Text == "仅主机可重开",
            "client sees host-only permission on original restart control");
        Check(GameManager.LastUsedPlayerPrefab == originalCharacter && ResourceCache.Acquires == 0 &&
            AmmonomiconDeathPageController.Queries == 0 && GameUIRoot.Instance.CameraEnabled &&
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
            menu.QuickRestartButton.Text == "native restart" && GameUIRoot.Instance.CameraEnabled &&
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

        public void RunFoyerRestart() { EnterFoyerRestart(); }
        private byte[] BuildPacket(byte type, int slot, Vector3 position) { return new byte[8]; }
        private void BroadcastPacket(byte[] packet) { Broadcasts++; }
        private void ReleaseRecoveryProtection() { }
        private void ResetCoopSession() { }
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
    public static GameObject LastUsedPlayerPrefab;
    public const float INVARIANT_DELTA_TIME = 0.02f;
    private bool m_loadingLevel;
    private IEnumerator delay;
    public bool IsLoadingLevel { get { return m_loadingLevel; } }
    public bool IsPaused, IsFoyer;
    public PlayerController PrimaryPlayer = new PlayerController { characterIdentity = PlayableCharacters.Gunslinger };
    public int TargetQuickRestartLevel = -1;
    public int DelayedStarts, QuickCalls, LastTarget;
    public bool CoordinatedAtQuick;
    public QuickRestartOptions LastOptions;
    public Dungeon Dungeon = new Dungeon();

    public void SetLoading(bool value) { m_loadingLevel = value; }
    public void ForceUnpause() { IsPaused = false; }

    private void StartCoroutine(IEnumerator routine)
    {
        DelayedStarts++;
        delay = routine.MoveNext() ? routine : null;
    }

    public void FinishDelay()
    {
        int remaining = 20;
        while (delay != null && remaining-- > 0)
            if (!delay.MoveNext()) delay = null;
        if (delay != null) throw new InvalidOperationException("Delay did not finish");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void QuickRestart(QuickRestartOptions options = default(QuickRestartOptions))
    {
        QuickCalls++;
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
        GameUIRoot.Instance.Selected = true;
        GameUIRoot.Instance.Answer = answer;
        if (pending != null && !pending.MoveNext()) pending = null;
    }

    private void ToggleVisibility(bool value) { Visible = value; }
}

public class dfControl { }
public class dfMouseEventArgs { }
public class dfButton : dfControl
{
    public string Text = "native restart";
    public int FocusCalls;
    public void Focus() { FocusCalls++; }
}
public struct QuickRestartOptions { public int NumMetas; }
public enum PlayableCharacters { Gunslinger, Eevee }
public enum GungeonFlags { GUNSLINGER_UNLOCKED }
public class PlayerController { public PlayableCharacters characterIdentity; }
public static class CharacterSelectController
{
    public static string GetCharacterPathFromQuickStart() { return "PlayerQuickStart"; }
}
public static class AmmonomiconDeathPageController
{
    public static int Queries;
    public static QuickRestartOptions GetNumMetasToQuickRestart()
    {
        Queries++;
        return default(QuickRestartOptions);
    }
}
public class GameStatsManager
{
    public static GameStatsManager Instance;
    public bool isChump;
    public bool GetFlag(GungeonFlags flag) { return false; }
}
public static class ResourceCache
{
    public static int Acquires;
    public static object Acquire(string path) { Acquires++; return new GameObject(PlayableCharacters.Eevee); }
}
public class GameUIRoot
{
    public static GameUIRoot Instance;
    public int Confirmations;
    public string LastPrompt;
    public bool Selected, Answer;
    public bool CameraEnabled = true;
    public void DoAreYouSure(string prompt) { Confirmations++; LastPrompt = prompt; Selected = false; }
    public bool HasSelectedAreYouSureOption() { return Selected; }
    public bool GetAreYouSureOption() { return Answer; }
    public void CheckKeepModifiersQuickRestart(int count) { DoAreYouSure("modifiers"); }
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
    public static class Time { public static float unscaledTime; }
    public class GameObject
    {
        private readonly PlayerController player;
        public GameObject(PlayableCharacters identity) { player = new PlayerController { characterIdentity = identity }; }
        public TComponent GetComponent<TComponent>() where TComponent : class { return player as TComponent; }
        public static implicit operator bool(GameObject value) { return value != null; }
    }
}
