// P5-27 视觉证据夹具（临时，2026-09-20）。
// 目的：在**单进程**里把产品自绘的提示/toast 真的画出来，并在**受控分辨率**下用引擎自己的
// 帧缓冲截图（`ScreenCapture.CaptureScreenshot`，尺寸 = 真实渲染分辨率）留下可度量的证据。
// 它不修改产品：所有会话状态都是走产品自己的入口（F9 面板同一入口 `OnSessionStartPressed`）
// 与原生菜单入口造出来的；分辨率走 `Screen.SetResolution`。
// 用法（见 tests/p527_visual_harness.ps1）：
//   -etgm-p527-visual            打开（缺省时本插件什么都不做）
//   -etgm-p527-out DIR           输出目录
//   -etgm-p527-window WxH        在菜单就绪后设置解析度
//   -etgm-p527-hold S            每张截图之间的间隔（默认 2s）
//   -etgm-p527-frames N          每个阶段抓 N 张（默认 3）
//   -etgm-p527-foyer-hint        额外尝试前厅集合提示（站到集合点旁边而不是点上）
//   -etgm-p527-exit-hint         额外尝试电梯待就位提示（传送到电梯旁但不站上平台）
//   -etgm-p527-kill              额外尝试自倒地提示（原生伤害致死）
//   -etgm-p527-settle            额外等待结算页
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using BepInEx;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

[BepInPlugin("com.local.etg.multiplayer.p527visual", "EtG P5-27 Visual Evidence", "1.0.0")]
[BepInDependency(EtgMultiplayerPlugin.PluginGuid)]
public sealed class P527VisualHarness : BaseUnityPlugin
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private const BindingFlags AnyMember = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private StreamWriter report;
    private EtgMultiplayerPlugin mod;
    private string outDirectory;
    private int windowWidth;
    private int windowHeight;
    private float holdSeconds = 2f;
    private int frames = 3;
    private bool foyerHint;
    private bool exitHint;
    private bool killPlayer;
    private bool wantSettlement;

    private void Awake()
    {
        if (Argument("-etgm-p527-visual") == null) return;
        string isolated = Path.Combine(Paths.GameRootPath, "multiplayer_mod/build/p527-visual-save");
        Directory.CreateDirectory(isolated);
        SaveManager.SavePath = isolated;
        SaveManager.OldSavePath = Path.Combine(isolated, "legacy");
        SaveManager.PreventMidgameSaveDeletionOnExit = true;
        Foyer.DoIntroSequence = false;
    }

    private IEnumerator Start()
    {
        if (Argument("-etgm-p527-visual") == null) yield break;
        outDirectory = Argument("-etgm-p527-out");
        if (string.IsNullOrEmpty(outDirectory))
            outDirectory = Path.Combine(Paths.GameRootPath, "multiplayer_mod/build/visual/p527-harness");
        Directory.CreateDirectory(outDirectory);
        report = new StreamWriter(Path.Combine(outDirectory,
            "report-" + (Argument("-etgm-p527-tag") ?? "V") + ".log"), false, Encoding.UTF8);
        report.AutoFlush = true;
        string window = Argument("-etgm-p527-window");
        if (!string.IsNullOrEmpty(window))
        {
            string[] parts = window.Split('x');
            if (parts.Length == 2)
            {
                int.TryParse(parts[0], out windowWidth);
                int.TryParse(parts[1], out windowHeight);
            }
        }
        string hold = Argument("-etgm-p527-hold");
        if (!string.IsNullOrEmpty(hold)) float.TryParse(hold, NumberStyles.Float, CultureInfo.InvariantCulture, out holdSeconds);
        string frameCount = Argument("-etgm-p527-frames");
        if (!string.IsNullOrEmpty(frameCount)) int.TryParse(frameCount, out frames);
        foyerHint = Argument("-etgm-p527-foyer-hint") != null;
        exitHint = Argument("-etgm-p527-exit-hint") != null;
        killPlayer = Argument("-etgm-p527-kill") != null;
        wantSettlement = Argument("-etgm-p527-settle") != null;
        Note("HARNESS start tag=" + (Argument("-etgm-p527-tag") ?? "V") + " window=" + window);

        float deadline = Time.realtimeSinceStartup + 90f;
        while (Time.realtimeSinceStartup < deadline)
        {
            if (EtgMultiplayerPlugin.Instance != null && GameManager.Instance != null
                && !GameManager.Instance.IsLoadingLevel
                && UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>() != null
                && InControl.InputManager.IsSetup)
                break;
            yield return null;
        }
        yield return null;
        yield return null;
        mod = EtgMultiplayerPlugin.Instance;
        if (mod == null) { Note("FAIL no plugin instance"); Done(false); yield break; }
        Note("menu ready screen=" + Screen.width + "x" + Screen.height + " fullscreen=" + Screen.fullScreen);

        if (windowWidth > 0 && windowHeight > 0)
        {
            Screen.SetResolution(windowWidth, windowHeight, false);
            yield return null;
            yield return null;
            Note("WINDOW requested=" + windowWidth + "x" + windowHeight + " actual=" + Screen.width + "x" + Screen.height
                + " hudScale=" + HudScaleText());
        }
        Capture("menu");

        // ---- native menu entry (same reflection entry points the four-player fixture uses) ----
        MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        typeof(MainMenuFoyerController).GetMethod("NewGameInternal", Hidden).Invoke(menu, null);
        float selectorDeadline = Time.realtimeSinceStartup + 20f;
        while (Time.realtimeSinceStartup < selectorDeadline
            && !(Foyer.Instance != null && Foyer.Instance.CurrentSelectedCharacterFlag != null)) yield return null;
        if (Foyer.Instance == null || Foyer.Instance.CurrentSelectedCharacterFlag == null)
        { Note("FAIL character selector"); Done(false); yield break; }

        FoyerCharacterSelectFlag selected = null;
        foreach (FoyerCharacterSelectFlag flag in UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>())
            if (flag != null && flag.CanBeSelected() && !flag.IsAlternateCostume) { selected = flag; break; }
        if (selected == null) { Note("FAIL no selectable base character"); Done(false); yield break; }
        Note("character=" + selected.CharacterPrefabPath);
        Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, selected));
        float playerDeadline = Time.realtimeSinceStartup + 20f;
        while (Time.realtimeSinceStartup < playerDeadline
            && !(GameManager.Instance.PrimaryPlayer != null && !GameManager.Instance.PrimaryPlayer.IsInputOverridden))
            yield return null;
        if (GameManager.Instance.PrimaryPlayer == null) { Note("FAIL no primary player"); Done(false); yield break; }
        Note("foyer player ready isFoyer=" + GameManager.Instance.IsFoyer + " screen=" + Screen.width + "x" + Screen.height
            + " hudScale=" + HudScaleText());

        if (foyerHint)
        {
            yield return YieldSeconds(1.5f);
            yield return FoyerHintBurst();
        }
        else
        {
            Capture("foyer");
        }

        // ---- session start through the product's own entry point ----
        GameManager.Instance.InitializeForRunWithSeed(438270);
        typeof(EtgMultiplayerPlugin).GetMethod("OnSessionStartPressed", Hidden).Invoke(mod, null);
        Note("session start pressed");
        float floorDeadline = Time.realtimeSinceStartup + 90f;
        while (Time.realtimeSinceStartup < floorDeadline && !FloorReady()) yield return null;
        if (!FloorReady()) { Note("FAIL floor not ready"); Done(false); yield break; }
        Note("FLOOR ready screen=" + Screen.width + "x" + Screen.height + " hudScale=" + HudScaleText()
            + " sessionStarted=" + Field<bool>("sessionStarted") + " vitals=" + Map("playerVitals").Count
            + " mySlot=" + Field<byte>("mySlot"));
        yield return YieldSeconds(1.5f);
        Note("after-first-draw nameFont=" + StyleFont("teamNameStyle") + " valueFont=" + StyleFont("teamValueStyle")
            + " hudScale=" + HudScaleText() + " settlementScale=" + SettlementScaleText()
            + " bannerFonts=" + StyleKeys("bannerStyles") + " tipFonts=" + StyleKeys("tipStyles"));
        yield return CaptureBurst("floor");

        if (exitHint) yield return ExitHintBurst();
        if (killPlayer) yield return KillSequence();
        if (wantSettlement) yield return SettlementSequence();
        Done(true);
    }

    private bool FloorReady()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.IsLoadingLevel || gm.IsFoyer || gm.PrimaryPlayer == null) return false;
        if (!Field<bool>("sessionStarted")) return false;
        return Map("playerVitals").Count > 0;
    }

    private IEnumerator YieldSeconds(float seconds)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < until) yield return null;
    }

    private IEnumerator CaptureBurst(string stage)
    {
        for (int i = 0; i < frames; i++)
        {
            Capture(stage + "-" + i);
            if (i + 1 < frames) yield return YieldSeconds(holdSeconds);
        }
    }

    private void Capture(string stage)
    {
        string path = Path.Combine(outDirectory, stage + "-" + (Argument("-etgm-p527-tag") ?? "V") + ".png");
        try
        {
            ScreenCapture.CaptureScreenshot(path);
            Note("CAPTURE " + stage + " path=" + path + " screen=" + Screen.width + "x" + Screen.height
                + " hudScale=" + HudScaleText());
        }
        catch (Exception e) { Note("CAPTURE-FAIL " + stage + ": " + e.Message); }
    }

    // Same recipe the four-player lifecycle fixture uses before it lands a real downing: drop the
    // armor, leave half a heart, wait out the native spawn invulnerability, then apply lethal damage
    // on the native entry point (ignoreInvulnerabilityFrames, as the fixture's incoming shot does).
    private IEnumerator KillSequence()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null) { Note("SKIP kill (no player)"); yield break; }
        player.healthHaver.Armor = 0f;
        player.healthHaver.ForceSetCurrentHealth(0.5f);
        float vulnerable = Time.realtimeSinceStartup + 12f;
        while (Time.realtimeSinceStartup < vulnerable
            && !(player.healthHaver.IsVulnerable && !player.spriteAnimator.QueryInvulnerabilityFrame()
                 && !player.IsEthereal)) yield return null;
        Note("KILL vulnerable=" + player.healthHaver.IsVulnerable + " invulnFrame="
            + player.spriteAnimator.QueryInvulnerabilityFrame() + " ethereal=" + player.IsEthereal
            + " hp=" + player.healthHaver.GetCurrentHealth());
        player.healthHaver.ApplyDamage(99999f, Vector2.right, "p527-visual", CoreDamageTypes.None,
            DamageCategory.Normal, true);
        float deadline = Time.realtimeSinceStartup + 20f;
        while (Time.realtimeSinceStartup < deadline
            && !(Field<bool>("localDowned") || player.healthHaver.IsDead)) yield return null;
        Note("after kill localDowned=" + Field<bool>("localDowned") + " isDead=" + player.healthHaver.IsDead
            + " hp=" + player.healthHaver.GetCurrentHealth() + " gameOverRequested=" + Field<bool>("gameOverRequested"));
        yield return CaptureBurst("downed");
    }

    private IEnumerator SettlementSequence()
    {
        float deadline = Time.realtimeSinceStartup + 45f;
        while (Time.realtimeSinceStartup < deadline
            && !(Field<bool>("settlementVisible") && (Field<bool>("settlementPending") || Field<bool>("settlementFinalized"))))
            yield return null;
        bool visible = Field<bool>("settlementVisible");
        bool pending = Field<bool>("settlementPending");
        bool finalized = Field<bool>("settlementFinalized");
        Note("settlement visible=" + visible + " pending=" + pending + " finalized=" + finalized
            + " gameOverRequested=" + Field<bool>("gameOverRequested")
            + " nativePaused=" + GameManager.Instance.IsPaused);
        yield return CaptureBurst(visible ? "settlement" : "no-settlement");
    }

    private IEnumerator FoyerHintBurst()
    {
        object door = null;
        bool skipped = false;
        float deadline = Time.realtimeSinceStartup + 12f;
        while (Time.realtimeSinceStartup < deadline && door == null)
        {
            door = FieldObject("foyerPartyDoor");
            if (door == null) yield return null;
        }
        if (door == null) { skipped = true; Note("SKIP foyer hint (no party door)"); }
        if (!skipped)
        {
            PlayerController player = GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null;
            Note("foyer hint door=" + door.GetType().Name + " player=" + (player != null) + " isFoyer="
                + (GameManager.Instance != null && GameManager.Instance.IsFoyer));
            if (player == null) Note("SKIP foyer hint (no player)");
            else
            {
                Vector2 target = Vector2.zero;
                bool pointOk = false;
                try
                {
                    MethodInfo point = typeof(EtgMultiplayerPlugin).GetMethod("FoyerAssemblyPoint",
                        BindingFlags.Static | BindingFlags.NonPublic);
                    target = (Vector2)point.Invoke(null, new object[] { door });
                    pointOk = true;
                }
                catch (Exception e) { Note("SKIP foyer hint (assembly point): " + e.GetType().Name + " " + e.Message); }
                if (pointOk)
                {
                    try
                    {
                        player.WarpToPoint(target + new Vector2(2.2f, 0f), false, true);
                        Note("foyer hint warp target=" + target.x.ToString("F1") + "," + target.y.ToString("F1")
                            + " player=" + player.transform.position.x.ToString("F1") + ","
                            + player.transform.position.y.ToString("F1"));
                    }
                    catch (Exception e) { Note("SKIP foyer hint (warp): " + e.GetType().Name + " " + e.Message); }
                }
            }
        }
        yield return CaptureBurst("foyer-hint");
    }

    private IEnumerator ExitHintBurst()
    {
        IList controllers = null;
        float scanDeadline = Time.realtimeSinceStartup + 15f;
        while (Time.realtimeSinceStartup < scanDeadline)
        {
            // The product scans for live departure controllers on its own timer; poll without
            // blocking the frame so that scan keeps running.
            controllers = FieldObject("exitControllers") as IList;
            if (controllers != null && controllers.Count > 0) break;
            yield return null;
        }
        if (controllers == null || controllers.Count == 0)
        {
            Note("SKIP exit hint (no exit controller)");
            yield break;
        }
        try
        {
            object elevator = controllers[0];
            Transform transform = Value<object>(elevator, "spawnTransform") as Transform;
            if (transform == null) { Note("SKIP exit hint (no spawn transform)"); yield break; }
            Vector2 platform = transform.position;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            player.WarpToPoint(platform + new Vector2(4f, 0f), false, true);
            Note("exit hint warp platform=" + platform.x.ToString("F1") + "," + platform.y.ToString("F1")
                + " player=" + player.transform.position.x.ToString("F1") + "," + player.transform.position.y.ToString("F1")
                + " controllers=" + controllers.Count);
        }
        catch (Exception e) { Note("SKIP exit hint: " + e.Message); yield break; }
        yield return CaptureBurst("exit-hint");
    }

    private string HudScaleText()
    {
        try
        {
            MethodInfo method = typeof(EtgMultiplayerPlugin).GetMethod("HudScale", Hidden);
            object value = method.Invoke(mod, null);
            return ((float)value).ToString("F4");
        }
        catch (Exception e) { return "n/a(" + e.Message + ")"; }
    }

    private string StyleFont(string name)
    {
        try
        {
            object style = FieldObject(name);
            if (style == null) return "null";
            PropertyInfo property = style.GetType().GetProperty("fontSize", AnyMember);
            if (property == null) return "n/a";
            return property.GetValue(style, null).ToString();
        }
        catch (Exception e) { return "n/a(" + e.Message + ")"; }
    }

    // Both scale factors the P5-27 change introduced are read straight out of the product, so the
    // factor behind a measured pixel ratio is a reading rather than an inference.
    private string SettlementScaleText()
    {
        try
        {
            MethodInfo method = typeof(EtgMultiplayerPlugin).GetMethod("SettlementPanelScale",
                AnyMember | BindingFlags.Static);
            object value = method.Invoke(method.IsStatic ? null : mod, null);
            return ((float)value).ToString("F4");
        }
        catch (Exception e) { return "n/a(" + e.Message + ")"; }
    }

    // UiSkin caches one style per font size, so the dictionary keys are the font sizes the notice
    // draws asked for. A banner key of 19 (instead of 14) is the 1440p font the notice really uses.
    private string StyleKeys(string fieldName)
    {
        try
        {
            Type skin = typeof(EtgMultiplayerPlugin).Assembly.GetType("EtgMultiplayer.UiSkin");
            if (skin == null) return "no-skin";
            FieldInfo field = skin.GetField(fieldName, BindingFlags.Static | BindingFlags.NonPublic);
            if (field == null) return "no-field";
            IDictionary table = field.GetValue(null) as IDictionary;
            if (table == null) return "null";
            List<int> keys = new List<int>();
            foreach (object key in table.Keys) keys.Add(Convert.ToInt32(key));
            keys.Sort();
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < keys.Count; i++)
            {
                if (i > 0) text.Append('/');
                text.Append(keys[i]);
            }
            return text.Length == 0 ? "empty" : text.ToString();
        }
        catch (Exception e) { return "n/a(" + e.Message + ")"; }
    }

    private void Done(bool ok)
    {
        Note(ok ? "HARNESS done" : "HARNESS aborted");
        try { report.Flush(); report.Dispose(); report = null; } catch (Exception) { }
        Application.Quit();
    }

    private void Note(string message)
    {
        if (report == null) return;
        report.WriteLine("[p527] t=" + Time.realtimeSinceStartup.ToString("F1", CultureInfo.InvariantCulture) + " " + message);
    }

    // A flag may be the last token on the command line, so "present" is reported as "" instead of
    // null - otherwise the final flag of the batch would silently look absent.
    private static string Argument(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length; i++)
        {
            if (!string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) continue;
            return i + 1 < args.Length ? args[i + 1] : "";
        }
        return null;
    }

    private object FieldObject(string name) { return Field<object>(name); }

    private T Field<T>(string name)
    {
        Type type = typeof(EtgMultiplayerPlugin);
        FieldInfo field = type.GetField(name, Hidden);
        // Session identity is required, unlike optional counters on older candidates.
        if (name == "sessionStarted" || name == "hosting" || name == "hostFloorCounter"
            || name == "mySlot" || name == "myFloor" || name == "sessionEpoch")
        {
            if (field != null) return (T)field.GetValue(mod);
            PropertyInfo property = type.GetProperty(name, AnyMember);
            if (property == null || !property.CanRead) throw new MissingMemberException(type.FullName, name);
            return (T)property.GetValue(mod, null);
        }
        object value = field == null ? null : field.GetValue(mod);
        return value is T ? (T)value : default(T);
    }

    private IDictionary Map(string name)
    {
        return FieldObject(name) as IDictionary ?? new Hashtable();
    }

    // Private fields of a base type are not returned without walking up the hierarchy, and the
    // departure controller keeps `spawnTransform` on a base class.
    private static T Value<T>(object instance, string name)
    {
        if (instance == null) return default(T);
        Type type = instance.GetType();
        while (type != null)
        {
            FieldInfo field = type.GetField(name, AnyMember);
            if (field != null)
            {
                object value = field.GetValue(instance);
                return value is T ? (T)value : default(T);
            }
            type = type.BaseType;
        }
        return default(T);
    }
}
