using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private List<dfControl> NativeHudObstacles()
    {
        GameUIRoot ui = GameUIRoot.Instance;
        List<dfControl> controls = new List<dfControl>();
        foreach (GameUIHeartController heart in ui.heartControllers)
            if (heart != null) controls.Add(heart.GetComponent<dfPanel>());
        foreach (GameUIBlankController blanks in ui.blankControllers)
            if (blanks != null && blanks.extantBlanks != null)
                foreach (dfSprite sprite in blanks.extantBlanks) controls.Add(sprite);
        foreach (dfLabel label in new dfLabel[] { ui.p_playerKeyLabel, ui.p_playerCoinLabel })
            if (label != null)
            {
                controls.Add(label);
                if (label.Parent != null)
                    foreach (dfControl child in label.Parent.Controls)
                        if (!controls.Contains(child)) controls.Add(child);
            }
        return controls;
    }

    private IEnumerator CaptureTeamHud(string stage)
    {
        yield return new WaitForEndOfFrame();
        float scale = Field<float>("hudScale"), bottom = Field<float>("teamVitalsBottom");
        Rect camera = Camera.main.pixelRect;
        Rect viewport = new Rect(camera.x, Screen.height - camera.yMax, camera.width, camera.height);
        int rows = Map("playerVitals").Count;
        Rect team = new Rect(viewport.x + 12f * scale, viewport.y + bottom - rows * 42f * scale,
            160f * scale, rows * 42f * scale);
        Check(rows == 4 && bottom > 0f && team.yMin >= viewport.yMin && team.xMin >= viewport.xMin
            && team.yMax <= viewport.yMax && team.xMax <= viewport.xMax,
            stage + " four HUD rows fit inside the rendered gameplay viewport");
        int measured = 0;
        foreach (dfControl control in NativeHudObstacles())
        {
            if (control == null || !control.IsVisible || !control.enabled
                || !control.gameObject.activeInHierarchy || control.Opacity <= 0f) continue;
            Rect rect = control.GetScreenRect();
            if (rect.width <= 1 || rect.height <= 1) continue;
            measured++;
            Check(!rect.Overlaps(team), stage + " team HUD does not overlap native " + control.name);
        }
        Check(measured >= 3, stage + " measures the real native hearts, blanks and counters");
        Texture2D frame = ScreenCapture.CaptureScreenshotAsTexture(1);
        Color32[] pixels = frame.GetPixels32();
        int barPixels = 0;
        for (int row = 0; row < rows; row++)
        {
            int left = Mathf.Max(0, Mathf.CeilToInt(team.xMin));
            int right = Mathf.Min(frame.width, Mathf.FloorToInt(team.xMin + 76f * scale));
            int top = Mathf.CeilToInt(team.yMin + (row * 42f + 19f) * scale);
            int end = Mathf.FloorToInt(team.yMin + (row * 42f + 25f) * scale);
            for (int y = Mathf.Max(0, top); y < Mathf.Min(frame.height, end); y++)
                for (int x = left; x < right; x++)
                {
                    Color32 pixel = pixels[(frame.height - 1 - y) * frame.width + x];
                    if (pixel.r > 150 && pixel.g < 100 && pixel.b < 120) barPixels++;
                }
        }
        Check(barPixels > 100, stage + " actual health-bar pixels are visible: " + barPixels);
        File.WriteAllBytes(Path.Combine(directory, stage + ".png"), frame.EncodeToPNG());
        UnityEngine.Object.Destroy(frame);
        using (StreamWriter file = new StreamWriter(Path.Combine(directory, "hud-layout.tsv"), true))
            file.WriteLine(stage + "\t" + Screen.width + "\t" + Screen.height + "\t"
                + viewport.x + "\t" + viewport.y + "\t" + team.yMin.ToString("R", CultureInfo.InvariantCulture)
                + "\t" + team.yMax.ToString("R", CultureInfo.InvariantCulture) + "\t" + measured + "\t" + barPixels);
    }

    private IEnumerator WaitHudVisible(string stage)
    {
        yield return WaitFor(stage, delegate
        {
            return GameUIRoot.Instance != null && GameUIRoot.Instance.IsCoreUIVisible()
                && Field<float>("teamVitalsBottom") > 0f;
        }, 8f);
        yield return YieldUnscaled(0.5f);
    }

    private IEnumerator CaptureNativePause(string stage)
    {
        PauseMenuController pause = GameUIRoot.Instance.PauseMenuPanel.GetComponent<PauseMenuController>();
        float deadline = Time.realtimeSinceStartup + 8f;
        float nextProbe = 0f;
        while (Time.realtimeSinceStartup < deadline)
        {
            yield return new WaitForEndOfFrame();
            Texture2D frame = ScreenCapture.CaptureScreenshotAsTexture(1);
            if (frame == null) { yield return null; continue; }
            Color32[] pixels = frame.GetPixels32();
            bool visible = GameManager.Instance.IsPaused && Pixelator.Instance.fade <= 0.01f;
            string probe = "HUD-PAUSE paused=" + GameManager.Instance.IsPaused
                + " fade=" + Pixelator.Instance.fade + " saturation=" + Pixelator.Instance.saturation
                + " camera=" + GameUIRoot.Instance.Manager.RenderCamera.enabled;
            foreach (dfButton button in new dfButton[] {
                pause.ReturnToGameButton, pause.OptionsButton, pause.ExitToMainMenuButton })
            {
                Rect rect = ControlScreenRect(button);
                int glyphs = 0;
                for (int y = Mathf.Max(0, (int)rect.yMin); y < Mathf.Min(frame.height, (int)rect.yMax); y++)
                    for (int x = Mathf.Max(0, (int)rect.xMin); x < Mathf.Min(frame.width, (int)rect.xMax); x++)
                    {
                        Color32 p = pixels[y * frame.width + x];
                        if (p.r >= 60 && p.g >= 60 && p.b >= 60
                            && Math.Abs(p.r - p.g) < 12 && Math.Abs(p.g - p.b) < 12) glyphs++;
                    }
                visible &= button.IsVisible && button.IsEnabled && glyphs > 12
                    && glyphs < rect.width * rect.height / 2;
                probe += " " + button.name + "=" + rect + "/" + glyphs
                    + "/v" + button.IsVisible + "/e" + button.IsEnabled + "/o" + button.Opacity
                    + "/color" + button.TextColor;
            }
            if (Time.realtimeSinceStartup >= nextProbe)
            {
                nextProbe = Time.realtimeSinceStartup + 2f;
                Log(probe);
                File.WriteAllBytes(Path.Combine(directory, stage + "-pending.png"), frame.EncodeToPNG());
            }
            if (visible)
            {
                File.WriteAllBytes(Path.Combine(directory, stage + ".png"), frame.EncodeToPNG());
                UnityEngine.Object.Destroy(frame);
                Check(true, stage + " renders native resume, options and room-exit glyphs after the pause transition");
                yield break;
            }
            UnityEngine.Object.Destroy(frame);
            yield return YieldUnscaled(0.1f);
        }
        Check(false, stage + " native pause commands do not render");
    }

    private IEnumerator RunHudScenario()
    {
        yield return RunFoyerScenario();
        if (failed) yield break;
        File.WriteAllText(Path.Combine(directory, "hud-layout.tsv"),
            "stage\twidth\theight\tviewportX\tviewportY\ttop\tbottom\tnativeControls\tbarPixels\n");
        float? oldAspect = BraveCameraUtility.OverrideAspect;
        try
        {
            for (int pass = 0; pass < 2; pass++)
            {
                int width = pass == 1 ? 640 : role == "A" ? 960 : role == "C" ? 800 : 1280;
                int height = pass == 1 ? 360 : role == "A" ? 540 : role == "B" ? 720 : 600;
                BraveCameraUtility.OverrideAspect = pass == 1 || role == "A" || role == "B" ? oldAspect
                    : role == "C" ? 16f / 9f : 4f / 3f;
                Screen.SetResolution(width, height, false);
                yield return WaitFor("HUD window reaches " + width + "x" + height, delegate
                {
                    return Screen.width == width && Screen.height == height;
                }, 10f);
                if (failed) yield break;
                yield return WaitHudVisible("native HUD is visible at the new resolution");
                yield return CaptureTeamHud("hud-size-" + pass);
                if (failed) yield break;
            }
        }
        finally { BraveCameraUtility.OverrideAspect = oldAspect; }
        Screen.SetResolution(960, 540, false);
        yield return WaitHudVisible("HUD recovers after resizing");
        GameUIRoot ui = GameUIRoot.Instance;
        ui.HideCoreUI("etgm-hud-test");
        yield return WaitFor("native core hide also hides the team HUD", delegate
        {
            return !ui.IsCoreUIVisible() && Field<float>("teamVitalsBottom") == 0f;
        }, 5f);
        yield return Capture("hud-core-hidden");
        ui.ShowCoreUI("etgm-hud-test");
        yield return WaitHudVisible("team HUD follows native core show");
        Minimap.Instance.ToggleMinimap(true, true);
        yield return WaitFor("expanded native map hides the team HUD", delegate
        {
            return Minimap.Instance.IsFullscreen && !ui.IsCoreUIVisible()
                && Field<float>("teamVitalsBottom") == 0f;
        }, 5f);
        yield return Capture("hud-map-open");
        Minimap.Instance.ToggleMinimap(false);
        yield return WaitHudVisible("closing the native map restores the HUD");
        GameManager.Instance.Pause();
        yield return WaitFor("native pause hides the team HUD", delegate
        {
            return GameManager.Instance.IsPaused && ui.PauseMenuPanel.IsVisible
                && Field<float>("teamVitalsBottom") == 0f;
        }, 5f);
        PauseMenuController pause = ui.PauseMenuPanel.GetComponent<PauseMenuController>();
        Check(pause.ExitToMainMenuButton.IsEnabled
            && pause.ExitToMainMenuButton.Text == (role == "A" ? "\u89e3\u6563\u623f\u95f4" : "\u9000\u51fa\u623f\u95f4"),
            "the native pause menu exposes the correct room exit command");
        yield return CaptureNativePause("hud-paused");
        if (failed) yield break;
        GameManager.Instance.Unpause();
        yield return WaitHudVisible("unpausing restores the team HUD");
        yield return CaptureTeamHud("hud-restored");
        if (failed) yield break;
        File.WriteAllText(Path.Combine(directory, "hud-states.tsv"),
            "coreHide\tcoreShow\tmapHide\tmapShow\tpauseHide\tpauseShow\n1\t1\t1\t1\t1\t1\n");
        yield return BossBarrier("hud-matrix-complete");
    }
}
