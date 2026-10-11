// 掉落物信息卡（左侧面板 + 地面掉落物白色描边）的**单进程视觉夹具**（临时，2026-09-20）。
// 目的：在**受控分辨率**下把面板真的画出来，用引擎自己的帧缓冲截图
//（`ScreenCapture.CaptureScreenshot`，PNG 尺寸 = 真实渲染分辨率，**不受桌面裁切影响**）留下可度量的证据；
// 同时演示文案 JSON 的**热更新**与**失败回落**两条路径（用户需求第③项）。
// 它不修改产品：会话/前厅/一层都走产品自己的入口（反射调 `OnSessionStartPressed`）与原生菜单入口，
// 分辨率走 `Screen.SetResolution`，掉落物走原生 `LootEngine.SpawnItem`。
//
// 方法学（常驻规则 R8）：**不要**用桌面截图判分辨率 —— 桌面会被物理屏裁切；这里一律用引擎帧缓冲。
// 用法见 `tests/dropinfo_visual_harness.ps1`：
//   -etgm-dropinfo-visual            打开（缺省时本夹具什么都不做）
//   -etgm-dropinfo-out DIR           输出目录（报告 + PNG）
//   -etgm-dropinfo-window WxH        菜单就绪后设置解析度
//   -etgm-dropinfo-file PATH         产品正在读的那份 JSON（本夹具会**当场改它**来演示热更新/回落）
//   -etgm-dropinfo-bundle DIR        装着 default/override/broken 三份 JSON 的目录
//   -etgm-dropinfo-tag TAG           PNG/报告文件名后缀
//   -etgm-dropinfo-hold S            每次截图之间的间隔（默认 1.5s）
//   -etgm-dropinfo-item ID           掉在地上的物品 id（0 = 自动挑一件非枪拾取物，默认 0；38 = 那把枪）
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

[BepInPlugin("com.local.etg.multiplayer.dropinfovisual", "EtG Drop-Info Visual Evidence", "1.0.0")]
[BepInDependency(EtgMultiplayerPlugin.PluginGuid)]
public sealed class DropInfoVisualHarness : BaseUnityPlugin
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private const BindingFlags AnyMember = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private StreamWriter report;
    private EtgMultiplayerPlugin mod;
    private string outDirectory;
    private string liveJsonPath;
    private string bundleDirectory;
    private int windowWidth;
    private int windowHeight;
    private int itemId = 0;
    private float holdSeconds = 1.5f;

    private void Awake()
    {
        if (Argument("-etgm-dropinfo-visual") == null) return;
        string isolated = Path.Combine(Paths.GameRootPath, "multiplayer_mod/build/dropinfo-visual-save");
        Directory.CreateDirectory(isolated);
        SaveManager.SavePath = isolated;
        SaveManager.OldSavePath = Path.Combine(isolated, "legacy");
        SaveManager.PreventMidgameSaveDeletionOnExit = true;
        Foyer.DoIntroSequence = false;
    }

    // JsonUtility 能不能吃**产品那个嵌套私有类**（含数组字段）？这是"文案 JSON 化"的地基，
    // 所以夹具自己先量一遍：三种形状（对象数组 / 平行字符串数组 / 产品的真实文档）各解析一次。
    private void ProbeJson()
    {
        try
        {
            string arrayOfObjects = "{\"title\":\"T\",\"entries\":[{\"key\":\"A\",\"text\":\"1\"},{\"key\":\"B\",\"text\":\"2\"}]}";
            string parallelArrays = "{\"title\":\"T\",\"keys\":[\"A\",\"B\"],\"texts\":[\"1\",\"2\"]}";
            JsonProbeDocument objects = JsonUtility.FromJson<JsonProbeDocument>(arrayOfObjects);
            JsonProbeParallel parallel = JsonUtility.FromJson<JsonProbeParallel>(parallelArrays);
            Note("PROBE shapes: arrayOfObjects=" + objects.entries.Length + "/" + objects.title
                + " firstKey=" + (objects.entries.Length > 0 ? objects.entries[0].key : "-")
                + " parallel=" + parallel.keys.Length + "/" + parallel.texts.Length
                + " first=" + (parallel.keys.Length > 0 ? parallel.keys[0] + ":" + parallel.texts[0] : "-"));
            if (string.IsNullOrEmpty(liveJsonPath) || !File.Exists(liveJsonPath))
            { Note("PROBE product skip (no json)"); return; }
            string json = File.ReadAllText(liveJsonPath);
            Type documentType = typeof(EtgMultiplayerPlugin).GetNestedType("DropInfoTextDocument",
                BindingFlags.NonPublic);
            if (documentType == null) { Note("PROBE FAIL no DropInfoTextDocument type"); return; }
            object parsed = JsonUtility.FromJson(json, documentType);
            Note("PROBE product reflect: title=" + Value<string>(parsed, "title")
                + " qualityKeys=" + JsonProbeLength(Value<object>(parsed, "qualityKeys"))
                + " qualityTexts=" + JsonProbeLength(Value<object>(parsed, "qualityTexts"))
                + " styleKeys=" + JsonProbeLength(Value<object>(parsed, "styleKeys"))
                + " styleTexts=" + JsonProbeLength(Value<object>(parsed, "styleTexts"))
                + " ownerTeammate=" + Value<string>(parsed, "ownerTeammate"));
        }
        catch (Exception e) { Note("PROBE FAIL " + e.GetType().Name + " " + e.Message); }
    }

    private static string JsonProbeLength(object value)
    {
        Array array = value as Array;
        if (array != null) return array.Length.ToString();
        return value == null ? "null" : "not-array(" + value.GetType().Name + ")";
    }

    [Serializable]
    private sealed class JsonProbeEntry
    {
        public string key = "";
        public string text = "";
    }

    [Serializable]
    private sealed class JsonProbeParallel
    {
        public string title = "";
        public string[] keys = new string[0];
        public string[] texts = new string[0];
    }

    [Serializable]
    private sealed class JsonProbeDocument
    {
        public int version;
        public string title = "";
        public JsonProbeEntry[] entries = new JsonProbeEntry[0];
    }

    private IEnumerator Start()
    {
        if (Argument("-etgm-dropinfo-visual") == null) yield break;
        outDirectory = Argument("-etgm-dropinfo-out");
        if (string.IsNullOrEmpty(outDirectory))
            outDirectory = Path.Combine(Paths.GameRootPath, "multiplayer_mod/build/visual/dropinfo-harness");
        Directory.CreateDirectory(outDirectory);
        string tag = Argument("-etgm-dropinfo-tag") ?? "V";
        report = new StreamWriter(Path.Combine(outDirectory, "report-" + tag + ".log"), false, Encoding.UTF8);
        report.AutoFlush = true;
        string window = Argument("-etgm-dropinfo-window");
        if (!string.IsNullOrEmpty(window))
        {
            string[] parts = window.Split('x');
            if (parts.Length == 2)
            {
                int.TryParse(parts[0], out windowWidth);
                int.TryParse(parts[1], out windowHeight);
            }
        }
        string hold = Argument("-etgm-dropinfo-hold");
        if (!string.IsNullOrEmpty(hold))
            float.TryParse(hold, NumberStyles.Float, CultureInfo.InvariantCulture, out holdSeconds);
        string item = Argument("-etgm-dropinfo-item");
        if (!string.IsNullOrEmpty(item)) int.TryParse(item, out itemId);
        liveJsonPath = Argument("-etgm-dropinfo-file");
        bundleDirectory = Argument("-etgm-dropinfo-bundle");
        Note("HARNESS start tag=" + tag + " window=" + window + " out=" + outDirectory);
        Note("HARNESS json live=" + liveJsonPath + " bundle=" + bundleDirectory
            + " default=" + File.Exists(Path.Combine(bundleDirectory ?? "", "default.json"))
            + " override=" + File.Exists(Path.Combine(bundleDirectory ?? "", "override.json"))
            + " broken=" + File.Exists(Path.Combine(bundleDirectory ?? "", "broken.json")));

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
        ProbeJson();
        mod = EtgMultiplayerPlugin.Instance;
        if (mod == null) { Note("FAIL no plugin instance"); Done(false); yield break; }
        Note("menu ready screen=" + Screen.width + "x" + Screen.height + " fullscreen=" + Screen.fullScreen);

        if (windowWidth > 0 && windowHeight > 0)
        {
            Screen.SetResolution(windowWidth, windowHeight, false);
            yield return null;
            yield return null;
            yield return YieldSeconds(1f);
            Note("WINDOW requested=" + windowWidth + "x" + windowHeight + " actual=" + Screen.width + "x"
                + Screen.height + " hudScale=" + HudScaleText() + " origin=" + OriginText());
        }

        // ---- 原生菜单入口（与 P5-27 夹具同一套反射入口）----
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

        GameManager.Instance.InitializeForRunWithSeed(438270);
        typeof(EtgMultiplayerPlugin).GetMethod("OnSessionStartPressed", Hidden).Invoke(mod, null);
        Note("session start pressed");
        float floorDeadline = Time.realtimeSinceStartup + 90f;
        while (Time.realtimeSinceStartup < floorDeadline && !FloorReady()) yield return null;
        if (!FloorReady()) { Note("FAIL floor not ready"); Done(false); yield break; }
        Note("FLOOR ready screen=" + Screen.width + "x" + Screen.height + " fullscreen=" + Screen.fullScreen
            + " hudScale=" + HudScaleText() + " origin=" + OriginText()
            + " sessionStarted=" + Field<bool>("sessionStarted") + " mySlot=" + Field<byte>("mySlot"));
        yield return YieldSeconds(1.5f);

        // ---- 掉落物：原生生成路径（与 `src/EtgMultiplayerPickups.cs:763` 同一个 `LootEngine.SpawnItem`）----
        DebrisObject debris = null;
        DebrisObject second = null;
        PickupObject template = null;
        try
        {
            template = ResolveFixtureItem();
            if (template == null) { Note("FAIL no pickup template id=" + itemId); Done(false); yield break; }
            Note("TEMPLATE id=" + itemId + " name=" + template.name + " display="
                + FixtureDisplayName(template) + " kind=" + template.GetType().Name
                + " pickupObjectId=" + template.PickupObjectId + " quality=" + template.quality);
            Vector2 here = GameManager.Instance.PrimaryPlayer.CenterPosition;
            debris = SpawnFixtureItem(template, here + new Vector2(0.9f, 0.2f));
            // 第二件：让候选数 = 2 ⇒ 卡片底部出现"V 切换"提示行（也顺带证明"只写最近那一个"）。
            second = SpawnFixtureItem(template, here + new Vector2(2.0f, 0.2f));
        }
        catch (Exception e) { Note("FAIL spawn: " + e.GetType().Name + " " + e.Message); Done(false); yield break; }
        if (debris == null) { Note("FAIL no debris"); Done(false); yield break; }
        yield return YieldSeconds(1.2f);
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        Vector2 itemPosition = debris.sprite != null
            ? debris.sprite.WorldCenter : (Vector2)debris.transform.position;
        Vector2 secondPosition = second != null && second.sprite != null
            ? second.sprite.WorldCenter : Vector2.zero;
        // 站到它**左**边 1.0f：命中半径 2.5f 内（第二件也在半径内 ⇒ 提示行会出现），但第一件更近 ⇒
        // 卡片写的一定是第一件（`sel=1/2`）；物件不被玩家挡住 ⇒ 描边/图标都可见。
        player.WarpToPoint(itemPosition + new Vector2(-1.0f, 0f), false, true);
        yield return YieldSeconds(1.5f);
        Note("ITEM id=" + itemId + " debris=" + debris.name + " pickupSelf=" + PickupIdText(debris)
            + " pickupChild=" + PickupChildIdText(debris) + " isPickupObject=" + IsPickupObjectText(debris)
            + " itemWorld=" + Fmt(itemPosition) + " playerWorld=" + Fmt(player.CenterPosition)
            + " dist=" + Vector2.Distance(player.CenterPosition, itemPosition).ToString("F2")
            + " second=" + Fmt(secondPosition) + " secondDist="
            + (second != null ? Vector2.Distance(player.CenterPosition, secondPosition).ToString("F2") : "-")
            + " " + ItemScreenText(debris));
        if (!WaitPanelDrawnUpTo(8f)) yield break;

        // ---- A：默认文案（= 出厂模板）----
        yield return Phase("A-default", "default.json");
        // ---- B：热更新：用户改文件 → 1Hz mtime 轮询后在**不重开游戏**的情况下换文案 ----
        yield return Phase("B-hot", "override.json");
        // ---- C：失败回落：写坏 JSON → 必须仍然画卡（用内置默认），且有界记一次失败 ----
        yield return Phase("C-fallback", "broken.json");
        // ---- D：修好文件 → 从内置默认恢复到 JSON（证明回落不粘住）----
        yield return Phase("D-restored", "default.json");
        Done(true);
    }

    // 等到卡片真的画出来（`dropInfoRectW > 0` 是产品自己记下的矩形读数）。
    private bool WaitPanelDrawnUpTo(float timeout)
    {
        float until = Time.realtimeSinceStartup + timeout;
        while (Time.realtimeSinceStartup < until)
        {
            if (Field<int>("dropInfoRectW") > 0) return true;
        }
        Note("FAIL panel never drawn within " + timeout.ToString("F0") + "s " + PanelStateText());
        Done(false);
        return false;
    }

    // 每一次 phase：换文件 → 等产品真的用上/回落 → 截图 + 记录产品状态与像素几何读数。
    private IEnumerator Phase(string stage, string jsonName)
    {
        string source = Path.Combine(bundleDirectory ?? "", jsonName);
        bool swapped = false;
        if (File.Exists(source) && !string.IsNullOrEmpty(liveJsonPath))
        {
            try { File.Copy(source, liveJsonPath, true); swapped = true; }
            catch (Exception e) { Note("SWAP-FAIL " + stage + ": " + e.Message); }
        }
        if (swapped) yield return WaitTextState(jsonName, 8f);
        Note("TEXT " + stage + " " + TextStateText());
        yield return CaptureBurst(stage);
        Note("PANEL " + stage + " " + PanelStateText() + " " + OutlineStateText());
    }

    // 热更新/回落都要给产品时间：轮询 1Hz ⇒ 等到"装载次数/失败次数真的变了"再走。
    private IEnumerator WaitTextState(string jsonName, float timeout)
    {
        long loads = Field<long>("dropInfoTextLoads");
        long failures = Field<long>("dropInfoTextFailures");
        bool wantFailure = jsonName == "broken.json";
        float until = Time.realtimeSinceStartup + timeout;
        while (Time.realtimeSinceStartup < until)
        {
            if (wantFailure ? Field<long>("dropInfoTextFailures") > failures
                : Field<long>("dropInfoTextLoads") > loads)
                break;
            yield return null;
        }
        yield return YieldSeconds(0.3f);
    }

    private IEnumerator YieldSeconds(float seconds)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < until) yield return null;
    }

    private IEnumerator CaptureBurst(string stage)
    {
        string tag = Argument("-etgm-dropinfo-tag") ?? "V";
        string path = Path.Combine(outDirectory, stage + "-" + tag + ".png");
        try
        {
            ScreenCapture.CaptureScreenshot(path);
            Note("CAPTURE " + stage + " path=" + path + " screen=" + Screen.width + "x" + Screen.height
                + " hudScale=" + HudScaleText());
        }
        catch (Exception e) { Note("CAPTURE-FAIL " + stage + ": " + e.Message); yield break; }
        yield return WaitForFile(path, 10f);
        yield return YieldSeconds(holdSeconds);
    }

    private IEnumerator WaitForFile(string path, float timeout)
    {
        float until = Time.realtimeSinceStartup + timeout;
        long last = -1;
        while (Time.realtimeSinceStartup < until)
        {
            long size = -1;
            try { if (File.Exists(path)) size = new FileInfo(path).Length; }
            catch (Exception) { }
            if (size > 0 && size == last) break;
            last = size;
            yield return null;
        }
        Note("PNG " + Path.GetFileName(path) + " bytes=" + (File.Exists(path) ? new FileInfo(path).Length : -1));
    }

    // ---- 读数（全部直接从产品字段反射读出，不是"推断"）----

    private string PanelStateText()
    {
        object row = FieldObject("dropInfoRow");
        return "rect=" + Field<int>("dropInfoRectX") + "," + Field<int>("dropInfoRectY") + ","
            + Field<int>("dropInfoRectW") + "x" + Field<int>("dropInfoRectH")
            + " scale=" + Value<float>(mod, "dropInfoRectScale").ToString("F4")
            + " screen=" + Field<int>("dropInfoScreenW") + "x" + Field<int>("dropInfoScreenH")
            + " rowName=" + (row != null ? Value<string>(row, "name") : "-")
            + " rowQuality=" + (row != null ? Value<string>(row, "quality") : "-")
            + " rowSub=" + (row != null ? Value<string>(row, "sub") : "-")
            + " candidates=" + CandidateCount();
    }

    private string TextStateText()
    {
        object active = FieldObject("dropInfoTextActive");
        long loads = Field<long>("dropInfoTextLoads");
        long failures = Field<long>("dropInfoTextFailures");
        long reloads = Field<long>("dropInfoTextReloads");
        return "source=" + (active != null ? "json" : "builtin")
            + " title=" + (active != null ? Value<string>(active, "title") : "(builtin)")
            + " qualityLabel=" + (active != null ? Value<string>(active, "qualityLabel") : "(builtin)")
            + " cycleHint=" + (active != null ? Value<string>(active, "cycleHint") : "(builtin)")
            + " loads=" + loads + " failures=" + failures + " reloads=" + reloads
            + " rawStamp=" + Field<long>("dropInfoTextStamp");
    }

    private string OutlineStateText()
    {
        object binding = FieldObject("pickupHighlight");
        if (binding == null) return "outline=none";
        object pickup = Value<object>(binding, "pickup");
        object sprite = Value<object>(binding, "sprite");
        object material = Value<object>(binding, "material");
        string color = "n/a";
        try
        {
            Material typed = material as Material;
            if (typed != null)
            {
                Color c = typed.GetColor("_OverrideColor");
                color = c.r.ToString("F2") + "," + c.g.ToString("F2") + "," + c.b.ToString("F2") + ","
                    + c.a.ToString("F2") + " cutoff=" + typed.GetFloat("_LuminanceCutoff").ToString("F2");
            }
        }
        catch (Exception e) { color = "err(" + e.GetType().Name + ")"; }
        string child = "-";
        try
        {
            PickupObject typedPickup = pickup as PickupObject;
            if (typedPickup != null && typedPickup.sprite != null)
            {
                Transform outline = typedPickup.sprite.transform.Find("BraveOutlineSprite");
                if (outline != null)
                {
                    Renderer renderer = outline.GetComponent<Renderer>();
                    child = outline.name + " renderer=" + (renderer != null ? renderer.enabled.ToString() : "none");
                }
            }
        }
        catch (Exception) { }
        return "outline=on color=" + color + " child=" + child + " applied=" + Field<long>("pickupHighlightApplied");
    }

    private string CandidateCount()
    {
        IList list = FieldObject("pickupHighlightCandidates") as IList;
        return (list != null ? list.Count : -1).ToString();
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

    private string OriginText()
    {
        try
        {
            MethodInfo method = typeof(EtgMultiplayerPlugin).GetMethod("HudOrigin", Hidden);
            object value = method.Invoke(mod, null);
            Vector2 origin = (Vector2)value;
            return origin.x.ToString("F1") + "," + origin.y.ToString("F1");
        }
        catch (Exception e) { return "n/a(" + e.Message + ")"; }
    }

    // 物件在屏幕上的位置与像素尺寸：PNG 侧的描边测量靠这两个读数定位搜索窗口。
    private string ItemScreenText(DebrisObject debris)
    {
        try
        {
            Camera camera = Camera.main;
            if (camera == null) return "itemScreen=n/a";
            PickupObject pickup = debris.GetComponent<PickupObject>();
            tk2dBaseSprite sprite = pickup != null ? pickup.sprite : debris.sprite;
            if (sprite == null) return "itemScreen=n/a";
            // 与产品的 `WorldToHud`（`src/EtgMultiplayerHud.cs:24-35`）同一套映射：用相机自己的
            // `pixelRect`，而不是裸 Screen ——纵横比不匹配时游戏会被**信箱化**，裸 Screen 会算错。
            Vector3 viewport = camera.WorldToViewportPoint(sprite.WorldCenter);
            Rect pixels = camera.pixelRect;
            float x = pixels.x + viewport.x * pixels.width;
            float y = Screen.height - pixels.yMax + (1f - viewport.y) * pixels.height;   // PNG 左上原点
            Vector2 size = sprite.GetBounds().size;
            float pixelsPerUnit = camera.pixelHeight / (camera.orthographicSize * 2f);
            return "itemScreen=" + x.ToString("F1") + "," + y.ToString("F1")
                + " itemSpriteWorld=" + size.x.ToString("F2") + "x" + size.y.ToString("F2")
                + " pxPerUnit=" + pixelsPerUnit.ToString("F2")
                + " itemPixels=" + (size.x * pixelsPerUnit).ToString("F1") + "x"
                + (size.y * pixelsPerUnit).ToString("F1")
                + " camera=" + camera.pixelWidth + "x" + camera.pixelHeight
                + " camRect=" + pixels.x.ToString("F0") + "," + pixels.y.ToString("F0") + ","
                + pixels.width.ToString("F0") + "x" + pixels.height.ToString("F0");
        }
        catch (Exception e) { return "itemScreen=err(" + e.GetType().Name + ")"; }
    }

    private static DebrisObject SpawnFixtureItem(PickupObject template, Vector2 where)
    {
        return LootEngine.SpawnItem(template.gameObject, where, Vector2.zero, 0f,
            invalidUntilGrounded: false, doDefaultItemPoof: false, disableHeightBoost: true);
    }

    private string PickupIdText(DebrisObject debris)
    {
        try
        {
            PickupObject pickup = debris.GetComponent<PickupObject>();
            return pickup != null ? pickup.PickupObjectId.ToString() : "-";
        }
        catch (Exception) { return "-"; }
    }

    private string PickupChildIdText(DebrisObject debris)
    {
        try
        {
            PickupObject pickup = debris.GetComponentInChildren<PickupObject>();
            return pickup != null ? pickup.name + "(" + pickup.PickupObjectId + ")" : "-";
        }
        catch (Exception) { return "-"; }
    }

    private static string IsPickupObjectText(DebrisObject debris)
    {
        try { return debris.IsPickupObject.ToString(); }
        catch (Exception) { return "-"; }
    }

    // `-etgm-dropinfo-item 0`（默认）= 自动挑一件**非枪**拾取物：只有"PickupObject 就挂在 debris 本体上"
    // 的那种才是描边/卡片的候选（`decompiled/DebrisObject.cs:269-271` 用 `GetComponent<PickupObject>()`
    // 自己判定；枪走 `DropGun` 会把枪挂成 debris 的子物体 ⇒ 面板/描边都看不到它，这是产品侧的既有缺口）。
    private PickupObject ResolveFixtureItem()
    {
        if (itemId > 0)
        {
            PickupObject explicitItem = PickupObjectDatabase.GetById(itemId);
            if (explicitItem != null) return explicitItem;
        }
        try
        {
            List<PickupObject> all = PickupObjectDatabase.Instance.Objects;
            for (int i = 0; i < all.Count; i++)
            {
                PickupObject candidate = all[i];
                if (candidate == null || candidate is Gun) continue;
                if (candidate.quality != PickupObject.ItemQuality.D) continue;
                if (candidate.name.Contains("(Clone)")) continue;
                if (candidate.PickupObjectId <= 0) continue;
                itemId = PickupObjectDatabase.GetId(candidate);
                return candidate;
            }
        }
        catch (Exception e) { Note("AUTO-ITEM failed: " + e.GetType().Name + " " + e.Message); }
        return null;
    }

    private static string FixtureDisplayName(PickupObject pickup)
    {
        try
        {
            string name = pickup.EncounterNameOrDisplayName;
            return string.IsNullOrEmpty(name) ? "-" : name;
        }
        catch (Exception) { return "-"; }
    }

    private static string Fmt(Vector2 value)
    {
        return value.x.ToString("F2") + "," + value.y.ToString("F2");
    }

    private bool FloorReady()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.IsLoadingLevel || gm.IsFoyer || gm.PrimaryPlayer == null) return false;
        if (!Field<bool>("sessionStarted")) return false;
        return (FieldObject("playerVitals") as IDictionary ?? new Hashtable()).Count > 0;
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
        report.WriteLine("[dropinfo] t=" + Time.realtimeSinceStartup.ToString("F1", CultureInfo.InvariantCulture)
            + " " + message);
    }

    // 末位开关也要能报"存在"（否则批处理最后一个开关会被当成"没出现"）。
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

    private object FieldObject(string name)
    {
        FieldInfo field = typeof(EtgMultiplayerPlugin).GetField(name, Hidden);
        return field == null ? null : field.GetValue(mod);
    }

    private T Field<T>(string name)
    {
        object value = FieldObject(name);
        return value is T ? (T)value : default(T);
    }

    // 基类的私有字段不走上层就找不到（描边绑定挂在基类字段上）。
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
