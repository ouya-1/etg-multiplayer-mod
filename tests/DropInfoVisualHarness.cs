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
using HarmonyLib;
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
    // #375：`ground`（缺省，原有那条地面路径）/ `pedestal` / `shop` / `thrown`（子级 Gun 形态）。
    private string sceneSource = "ground";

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
        string source = Argument("-etgm-dropinfo-source");
        if (!string.IsNullOrEmpty(source)) sceneSource = source;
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

        // 2026-10-30（#375）：**不再靠联机出发离开前厅**。
        //   * 联机出发现在由 `FoyerLobbyRules.CanStart` 把关，要求大厅里 ≥2 名成员（`src/EtgMultiplayerLobbyRules.cs:58-64`），
        //     单进程夹具永远按不出出发（实测 t=97.7 仍是 `FAIL floor not ready`）。
        //   * 夹具自己调原生 `LoadNextLevel()` 也没用：宿主的换层入口被
        //     `TryBeginHostCheckpoint` 挡在没有会话的那一侧（`src/EtgMultiplayerFloors.cs:380-392`）。
        // 本票要证的三条来源（奖励台 / 商店 / 丢出的枪）与 2.5f 候选整套逻辑**都不读 `sessionStarted`**
        //（`src/EtgMultiplayerPickupHighlight.cs:205-215` 只看 dungeon/loading/paused/玩家/房间），
        // 前厅本身就是一个 `RoomHandler`，所以这四项全部在**前厅**里拍，证据里如实记录场景。
        GameManager.Instance.InitializeForRunWithSeed(438270);
        float floorDeadline = Time.realtimeSinceStartup + 60f;
        while (Time.realtimeSinceStartup < floorDeadline && !FloorReady()) yield return null;
        if (!FloorReady())
        {
            Note("FAIL foyer not ready isFoyer=" + GameManager.Instance.IsFoyer
                + " loading=" + GameManager.Instance.IsLoadingLevel
                + " player=" + (GameManager.Instance.PrimaryPlayer != null));
            Done(false);
            yield break;
        }
        Note("SCENE foyer=" + GameManager.Instance.IsFoyer
            + " tileset=" + GameManager.Instance.Dungeon.tileIndices.tilesetId
            + " screen=" + Screen.width + "x" + Screen.height + " fullscreen=" + Screen.fullScreen
            + " hudScale=" + HudScaleText() + " origin=" + OriginText()
            + " sessionStarted=" + Field<bool>("sessionStarted") + " mySlot=" + Field<byte>("mySlot")
            + " room=" + (GameManager.Instance.PrimaryPlayer.CurrentRoom != null
                ? GameManager.Instance.PrimaryPlayer.CurrentRoom.GetRoomName() : "-"));
        yield return YieldSeconds(1.5f);

        // ---- #375：奖励台 / 商店 / 丢出的枪 三条来源各拍一轮（各自走**原生**的生成路径）----
        if (sceneSource != "ground")
        {
            yield return SourceScene();
            yield break;
        }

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

    // #375：三条新来源各跑一次。每一步都读产品自己的窗口行读数（srcGround/srcPedestal/srcShop/hit*），
    // 所以"候选是不是从这条来源进来的"与"卡片/描边跟没跟上"是两个各自可查的事实。
    private IEnumerator SourceScene()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        RoomHandler room = player.CurrentRoom;
        if (room == null) { Note("FAIL no current room"); Done(false); yield break; }
        bool ok;
        Vector2 spot;
        if (sceneSource == "pedestal") ok = PreparePedestal(player, room, out spot);
        else if (sceneSource == "shop") ok = PrepareShop(player, room, out spot);
        else if (sceneSource == "thrown") ok = PrepareThrownGun(player, room, out spot);
        else { Note("FAIL unknown source " + sceneSource); Done(false); yield break; }
        if (!ok) { Note("FAIL fixture could not build source=" + sceneSource); Done(false); yield break; }
        // 站到它上面：前厅地面上本来就可能有别的拾取物，只有让本票来源成为**最近**那件，
        // "选中 / 描边 / 卡片"的读数才是在回答本票的问题。产品自己的 2.5f 半径不变。
        player.WarpToPoint(spot, false, true);
        yield return YieldSeconds(2.5f);
        Note("SOURCE " + sceneSource + " " + SourceReadings());
        if (!WaitPanelDrawnUpTo(8f)) yield break;
        // #375 读数口径：候选列表与卡片必须**同一次扫描**读。上一版先读候选、1.6 s 后才读卡片，
        // 产品 20 Hz 会重扫，两次之间候选可能换了人，于是出现「候选首项 MetalSkin、卡片印别的」的假矛盾。
        // 这里在读卡片的同时再取一次候选，两行都是同一时刻的事实。
        Note("SOURCE-PANEL " + sceneSource + " " + PanelStateText() + " " + OutlineStateText()
            + " atPanel=" + SourceReadings());
        yield return CaptureBurst(sceneSource);
        // 走开再回来：离开 2.5f 后提示必须清掉（不是永久粘住）。
        Vector2 away = player.CenterPosition + new Vector2(12f, 0f);
        player.WarpToPoint(away, false, true);
        yield return YieldSeconds(2f);
        Note("SOURCE-LEFT " + sceneSource + " " + SourceReadings()
            + " row=" + (FieldObject("dropInfoRow") != null ? "stuck" : "cleared"));
        Done(true);
    }

    // 整份候选清单（顺序 = 产品自己的最近优先）：用来证明"选中那件就是本票来源的那件"，
    // 而不只是"进了候选"。每项写内容名、平方距离、候选身份，以及它是否就是本次夹具造的那件。
    private string CandidateList()
    {
        IList list = FieldObject("pickupHighlightCandidates") as IList;
        if (list == null) return "sel=-";
        StringBuilder text = new StringBuilder("sel=[");
        for (int i = 0; i < list.Count; i++)
        {
            object entry = list[i];
            object pickup = Value<object>(entry, "pickup");
            PickupObject typed = pickup as PickupObject;
            if (i > 0) text.Append(';');
            text.Append(i).Append(':')
                .Append(typed != null ? typed.name : "-").Append('@')
                .Append(Value<float>(entry, "distanceSquared").ToString("F2"))
                .Append('#').Append(Value<int>(entry, "instanceId"));
        }
        return text.Append(']').ToString();
    }

    // 候选列表里的 `name` 是 prefab 名（`MetalSkin`），卡片印的是**显示名**（`Potion of Lead Skin`）。
    // 两者不是一回事：只读候选名会让人以为「卡片印的不是选中那件」。这里把选中项的显示名一并读出来。
    private string SelectedDisplayName()
    {
        IList list = FieldObject("pickupHighlightCandidates") as IList;
        if (list == null || list.Count == 0) return "-";
        int index = Field<int>("pickupHighlightSelection");
        if (index < 0 || index >= list.Count) return "-";
        object entry = list[index];
        PickupObject typed = Value<object>(entry, "pickup") as PickupObject;
        if (typed == null) return "-";
        try
        {
            return typed.EncounterNameOrDisplayName + "(" + typed.PickupObjectId + ")";
        }
        catch (Exception) { return "?"; }
    }

    private string SourceReadings()
    {
        return "srcGround=" + Field<long>("pickupHighlightGroundSeen")
            + " srcPedestal=" + Field<long>("pickupHighlightPedestalSeen")
            + " srcShop=" + Field<long>("pickupHighlightShopSeen")
            + " hitPedestal=" + Field<long>("pickupHighlightPedestalHits")
            + " hitShop=" + Field<long>("pickupHighlightShopHits")
            + " hitChildGun=" + Field<long>("pickupHighlightChildGunHits")
            + " candidates=" + CandidateCount() + " selectedName=" + SelectedDisplayName() + " " + CandidateList();
    }

    // 奖励台：原生 RewardPedestal.Spawn（decompiled/RewardPedestal.cs:111-122）+ 它自己 RegisterInteractable；
    // contents 由 ForceConfiguration 自己决定（decompiled/RewardPedestal.cs:538-541）。
    private bool PreparePedestal(PlayerController player, RoomHandler room, out Vector2 spot)
    {
        spot = Vector2.zero;
        try
        {
            RewardPedestal prefab = PedestalPrefab();
            if (prefab == null) { Note("FAIL no pedestal prefab"); return false; }
            // 内容先钉死再配置：`DetermineContents` 只在 `contents == null` 时才随机（decompiled/RewardPedestal.cs:255-299），
            // 这样这一轮的"台上是什么"是夹具决定的、可复述的，不是随机掉落表的重抽结果。
            PickupObject template = ResolveFixtureItem();
            if (template == null) { Note("FAIL no pedestal item template"); return false; }
            IntVector2 cell = player.CenterPosition.ToIntVector2(VectorConversions.Floor) + IntVector2.Right;
            RewardPedestal view = RewardPedestal.Spawn(prefab, cell, room);
            if (view == null) { Note("FAIL pedestal spawn"); return false; }
            view.contents = template;
            view.ForceConfiguration();
            FieldInfo displayField = AccessTools.Field(typeof(RewardPedestal), "m_itemDisplaySprite");
            tk2dBaseSprite display = displayField.GetValue(view) as tk2dBaseSprite;
            Note("PEDESTAL name=" + view.name + " cell=" + cell.x + "," + cell.y
                + " contents=" + (view.contents != null
                    ? view.contents.name + "(" + view.contents.PickupObjectId + ")" : "-")
                + " display=" + (display != null ? Fmt(display.WorldCenter) : "-")
                + " template=" + (view.contents != null && view.contents.sprite != null
                    ? Fmt(view.contents.sprite.WorldCenter) : "-")
                + " pickedUp=" + view.pickedUp);
            if (view.contents == null || display == null) return false;
            spot = display.WorldCenter;
            return true;
        }
        catch (Exception e) { Note("FAIL pedestal: " + e.GetType().Name + " " + e.Message); return false; }
    }

    // 商店：ShopItemController.Initialize(PickupObject, BaseShopController) 要求父商店非空，夹具里没有真商店，
    // 所以按 InitializeInternal（decompiled/ShopItemController.cs:130-190）自己摆：空 GameObject +
    // 组件 + 自己的 tk2dSprite + RoomHandler.RegisterInteractable。item 与 sprite 是同一对字段，
    // 只是不跑那段依赖父商店的定价/朝向分支。
    private bool PrepareShop(PlayerController player, RoomHandler room, out Vector2 spot)
    {
        spot = Vector2.zero;
        try
        {
            PickupObject template = ResolveFixtureItem();
            if (template == null) { Note("FAIL no shop item template"); return false; }
            GameObject shelf = new GameObject("Shop item fixture");
            Transform transform = shelf.transform;
            transform.position = (player.CenterPosition + new Vector2(1.2f, 0f)).ToVector3ZUp();
            transform.parent = room.hierarchyParent;
            ShopItemController controller = shelf.AddComponent<ShopItemController>();
            controller.item = template;
            tk2dSprite sprite = shelf.AddComponent<tk2dSprite>();
            controller.sprite = sprite;
            tk2dSprite source = template.GetComponent<tk2dSprite>();
            if (source == null) source = template.GetComponentInChildren<tk2dSprite>();
            sprite.SetSprite(source.Collection, source.spriteId);
            sprite.PlaceAtPositionByAnchor(transform.position, tk2dBaseSprite.Anchor.MiddleCenter);
            sprite.HeightOffGround = 1f;
            sprite.UpdateZDepth();
            if (!room.IsRegistered(controller)) room.RegisterInteractable(controller);
            Note("SHOP item=" + template.name + "(" + template.PickupObjectId + ")"
                + " shelf=" + Fmt(sprite.WorldCenter) + " template="
                + (template.sprite != null ? Fmt(template.sprite.WorldCenter) : "-")
                + " registered=" + room.IsRegistered(controller));
            spot = sprite.WorldCenter;
            return true;
        }
        catch (Exception e) { Note("FAIL shop: " + e.GetType().Name + " " + e.Message); return false; }
    }

    // 丢枪：原生 Gun.DropGun（LootEngine.SpawnItem 对 Gun 走的就是它），枪挂在弹丸碎片的**子级**。
    private bool PrepareThrownGun(PlayerController player, RoomHandler room, out Vector2 spot)
    {
        spot = Vector2.zero;
        try
        {
            Gun gun = null;
            if (player.inventory != null && player.inventory.AllGuns != null
                && player.inventory.AllGuns.Count > 0)
                gun = player.inventory.AllGuns[0];
            if (gun == null) { Note("FAIL no gun in inventory"); return false; }
            DebrisObject debris = gun.DropGun(1f);
            if (debris == null) { Note("FAIL DropGun"); return false; }
            Vector2 where = player.CenterPosition + new Vector2(1.2f, 0f);
            debris.transform.position = where.ToVector3ZUp();
            if (debris.sprite != null)
                debris.sprite.PlaceAtPositionByAnchor(where, tk2dBaseSprite.Anchor.MiddleCenter);
            PickupObject self = debris.GetComponent<PickupObject>();
            PickupObject child = debris.GetComponentInChildren<PickupObject>();
            Note("THROWN debris=" + debris.name + " self=" + (self != null ? self.name : "-")
                + " child=" + (child != null ? child.name + "(" + child.PickupObjectId + ")" : "-")
                + " at=" + Fmt(where));
            if (child == null) return false;
            spot = where;
            return true;
        }
        catch (Exception e) { Note("FAIL thrown: " + e.GetType().Name + " " + e.Message); return false; }
    }

    // 原生奖励台预制体：与产品 PedestalPrefab(variant) 同一个来源表。
    private static RewardPedestal PedestalPrefab()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.Dungeon == null || gm.Dungeon.sharedSettingsPrefab == null) return null;
        WeightedGameObjectCollection table = gm.Dungeon.sharedSettingsPrefab.ChestsForBosses;
        if (table == null || table.elements == null) return null;
        for (int i = 0; i < table.elements.Count; i++)
        {
            WeightedGameObject entry = table.elements[i];
            if (entry == null || entry.gameObject == null) continue;
            RewardPedestal pedestal = entry.gameObject.GetComponent<RewardPedestal>();
            if (pedestal != null) return pedestal;
        }
        return null;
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

    // 场景就绪 = 不在加载中、本端有玩家、而且玩家已经落在某个房间里。
    // 前厅同样满足（它就是一个 `RoomHandler`）；不再要求 `!IsFoyer`，原因见 Start 里的注释。
    private bool FloorReady()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.IsLoadingLevel || gm.Dungeon == null) return false;
        PlayerController player = gm.PrimaryPlayer;
        return player != null && player.CurrentRoom != null;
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
