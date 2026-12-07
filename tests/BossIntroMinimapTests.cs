using System;
using System.Collections.Generic;

public class Minimap
{
    public static Minimap Instance;
    public bool TemporarilyPreventMinimap, fullscreen = true;
    public int toggles;
    public void ToggleMinimap(bool value) { fullscreen = value; toggles++; }
}
public class CameraController
{
    public float OverrideZoomScale = 1, CurrentZoomScale = 1;
    public void StopTrackingPlayer() { }
    public void StartTrackingPlayer() { }
    public void SetManualControl(bool value, bool unused = false) { }
}
public class PlayerController
{
    public readonly HashSet<string> locks = new HashSet<string>();
    public void SetInputOverride(string key) { locks.Add(key); }
    public void ClearInputOverride(string key) { locks.Remove(key); }
}
public class GameManager
{
    public static GameManager Instance;
    public static bool IsBossIntro;
    public bool PreventPausing;
    public PlayerController PrimaryPlayer = new PlayerController();
    public CameraController MainCameraController = new CameraController();
}
public class GameUIRoot
{
    public static GameUIRoot Instance = new GameUIRoot();
    public GameUIRoot bossController { get { return this; } }
    public void EndBossPortraitEarly() { }
    public void HideCoreUI(string key) { }
    public void ShowCoreUI(string key) { }
    public void ToggleLowerPanels(bool a, bool b, string key) { }
}
public static class BraveTime
{
    public static void RegisterTimeScaleMultiplier(float value, object owner) { }
    public static void ClearMultiplier(object owner) { }
}
public partial class EtgMultiplayerPlugin
{
    private readonly object gameObject = new object();
    private bool clientBossIntro, bossSavedPreventPausing, bossSavedPreventMinimap, personalPauseActive;
    private void EndPersonalBook() { }
    private void HandoffPersonalPause() { personalPauseActive = false; }
    private float bossSavedZoomTarget, bossSavedZoomCurrent;
    private Minimap bossIntroMinimap;
    private static int checks;
    private static void Check(bool value, string label)
    { checks++; if (!value) throw new Exception("FAIL: " + label); }
    public static int Main()
    {
        try
        {
            foreach (bool hidden in new[] { false, true })
            {
                var p = new EtgMultiplayerPlugin();
                GameManager gm = GameManager.Instance = new GameManager();
                gm.PrimaryPlayer.locks.Add("other-owner");
                Minimap map = Minimap.Instance = new Minimap { TemporarilyPreventMinimap = hidden };
                p.BeginClientBossIntro();
                Check(map.TemporarilyPreventMinimap, "intro hides minimap");
                Check(!map.fullscreen && map.toggles == 1, "intro closes fullscreen map");
                Check(gm.PrimaryPlayer.locks.Contains("etgm-boss-intro"), "input lock retained");
                p.BeginClientBossIntro();
                Check(map.toggles == 1, "duplicate begin is idempotent");
                p.EndClientBossIntro();
                Check(map.TemporarilyPreventMinimap == hidden, "previous minimap state restored");
                Check(p.bossIntroMinimap == null, "minimap ownership cleared");
                Check(!map.fullscreen, "ending does not reopen fullscreen map");
                Check(!gm.PrimaryPlayer.locks.Contains("etgm-boss-intro")
                    && gm.PrimaryPlayer.locks.Contains("other-owner"), "only intro input released");
                map.TemporarilyPreventMinimap = !hidden;
                p.EndClientBossIntro();
                Check(map.TemporarilyPreventMinimap == !hidden, "duplicate end leaves later owner intact");
            }
            var client = new EtgMultiplayerPlugin();
            GameManager.Instance = new GameManager();
            Minimap old = Minimap.Instance = new Minimap();
            client.BeginClientBossIntro();
            var replacement = Minimap.Instance = new Minimap { TemporarilyPreventMinimap = true };
            GameManager.Instance = null;
            client.EndClientBossIntro();
            Check(!old.TemporarilyPreventMinimap, "missing game manager still restores owned map");
            Check(replacement.TemporarilyPreventMinimap && replacement.toggles == 0,
                "replacement scene map untouched");
            Check(client.bossIntroMinimap == null, "scene cleanup releases reference");
            GameManager.Instance = new GameManager();
            Minimap.Instance = null;
            client.BeginClientBossIntro();
            client.EndClientBossIntro();
            Check(!client.clientBossIntro, "absent minimap does not block intro cleanup");
            for (int room = 0; room < 3; room++)
            {
                Minimap.Instance = new Minimap();
                client.BeginClientBossIntro();
                Check(Minimap.Instance.TemporarilyPreventMinimap, "consecutive intro hidden");
                client.EndClientBossIntro();
                Check(!Minimap.Instance.TemporarilyPreventMinimap, "consecutive intro restored");
            }
            Console.WriteLine("PASS checks=" + checks);
            return 0;
        }
        catch (Exception e) { Console.WriteLine(e.Message); return 1; }
    }
}
