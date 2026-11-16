using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

// 2026-10-27 联机界面与远端呈现取证（refs #364 #365 #366）。只有 `-etgm-real-ui-capture true` 才启用，
// 缺省时下面每个入口第一行就返回，既有运行逐字不变。它是记录器：读产品字段、截图、写一行读数；
// 产品状态只动三处且都是本端、可复原的——F9 面板显示标志开一帧再关、取证窗口内的本机移动输入，
// 以及两段窗口之间把本端 RemotePlayerPlayout 关掉再恢复（同一局、同一网络剖面下对比旧外推与播放缓冲）。
// 结算段走产品自己的倒地入口（与四人 WIPE-ONLY 用例同一入口），不调用原版 Die。
public sealed partial class RealPlayProbe
{
    // 双方同一节拍左右往返：每段 0.9 秒、每个窗口 12 秒，两个窗口的「真实折返」次数相同，
    // 多出来的速度符号翻转就是呈现层自己造出来的回退。
    private const float UiNetSegmentSeconds = 0.9f;
    private const float UiNetWindowSeconds = 12f;
    // 单帧 x 位移小于这个值不参与方向判断（停顿、碰墙时的亚像素抖动不算翻转）。
    private const float UiNetFlipStep = 0.01f;
    private FieldInfo uiNetPeerClockField;
    private PropertyInfo uiNetClockStarted, uiNetClockDelay, uiNetClockLate;

    private bool UiNetCaptureMode { get { return Arg("-etgm-real-ui-capture") == "true"; } }

    // #365：`-etgm-real-ui-settlement victory` 时，结算段改走产品的通关入口 `RequestVictorySettlement`
    // （与原生胜利页前缀 `CoopVictoryPagePrefix` 同一入口），只在主机 A 调用；客机不调任何入口，只跟随
    // 主机广播的结算表。缺省仍是双端倒地的「本局结束」，既有运行逐字不变。
    private bool UiNetVictorySettlement { get { return Arg("-etgm-real-ui-settlement") == "victory"; } }

    // 每张截图的读数都带本端画面尺寸（#365 两档分辨率：一端 1920x1080、另一端 960x540）。
    private static string UiNetScreen() { return " screen=" + Screen.width + "x" + Screen.height; }

    // ScreenCapture 在本帧末尾才取画面：截图调用之后同一帧里切页/关面板，图里就是下一页。
    // 所以每次截图后先停一会儿，再动任何显示状态。
    private const float UiNetSettleAfterCapture = 0.5f;

    // 结算页会暂停游戏（timeScale 0），`new WaitForSeconds` 在暂停时永不完成——run b 的探针就停在
    // 「settlement finalized」之后整段不前进。截图段的停顿一律按真实时间等，与是否暂停无关。
    private IEnumerator UiNetWait(float seconds)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < until) yield return null;
    }

    private IEnumerator UiNetCaptureMenu()
    {
        if (!UiNetCaptureMode) yield break;
        // 主菜单「就绪」时原生淡入还没走完（实测 1 秒时几乎全黑），多等一会儿。
        yield return UiNetWait(4f);
        yield return WaitForPhotoFrame("ui-menu");
        CaptureProbeScreenshot(Path.Combine(output, "ui-menu.png"));
        yield return UiNetWait(UiNetSettleAfterCapture);
        Log("UINET-CAPTURE stage=menu" + UiNetScreen());
        // 主机这一端顺带拍主菜单联机页：浏览（打开即是）/ 建房表单 / 方式选择 / IP 直连 / 房间页（四人看板）。
        // 只切换页面显示，不建房、不加入；浏览页只发一次只读的房间列表查询。拍完原样关回原生菜单。
        // #365：A 以 -etgm-autohost 启动，主菜单里一直在主持，TeamRoomOpen() 为真，切到 Steam 视图就是
        // 四格看板（标题「集结队伍」、房主卡 + 三个空位）。runner 要等 A-selected.ok 才启动 B，所以 A 在主菜单
        // 里看不到 B（2026-10-29 u365-c：等 B 就卡到 STARTUP_SELECTION_TIMEOUT），看板只拍房主一人的形态。
        if (role != "A") yield break;
        MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        MethodInfo open = AccessTools.Method(typeof(EtgMultiplayerPlugin), "OpenNativeNetworkMenu");
        MethodInfo view = AccessTools.Method(typeof(EtgMultiplayerPlugin), "SetNetworkMenuView");
        MethodInfo close = AccessTools.Method(typeof(EtgMultiplayerPlugin), "CloseNativeNetworkMenu");
        Check(menu != null && open != null && view != null && close != null, "native network menu entry points exist");
        Type views = view.GetParameters()[0].ParameterType;
        string[] pages = { "SteamBrowser", "SteamCreate", "Choose", "Join", "Steam" };
        open.Invoke(mod, new object[] { menu });
        try
        {
            for (int i = 0; i < pages.Length; i++)
            {
                bool board = pages[i] == "Steam";
                if (i > 0) view.Invoke(mod, new object[] { Enum.Parse(views, pages[i]) });
                yield return UiNetWait(i == 0 ? 3f : board ? 1.5f : 1f);
                string page = board ? "board" : pages[i].ToLowerInvariant();
                yield return WaitForPhotoFrame("ui-lobby-" + page);
                CaptureProbeScreenshot(Path.Combine(output, "ui-lobby-" + page + ".png"));
                yield return UiNetWait(UiNetSettleAfterCapture);
                Log("UINET-CAPTURE stage=lobby-" + (board ? "board" : pages[i]) + UiNetScreen() + UiNetLobbyMetrics());
            }
        }
        finally { close.Invoke(mod, new object[] { true }); }
        yield return UiNetWait(1f);
    }

    // #365：大厅缩放读数——GUIManager 的 UIScale 与虚拟尺寸、大厅位图字号、14 号状态行实际 TextScale、
    // 角标空位与当前成员位图。只读。
    private string UiNetLobbyMetrics()
    {
        try
        {
            dfControl menuPanel = AccessTools.Field(typeof(EtgMultiplayerPlugin), "networkMenu").GetValue(mod) as dfControl;
            dfLabel title = AccessTools.Field(typeof(EtgMultiplayerPlugin), "networkMenuTitle").GetValue(mod) as dfLabel;
            dfLabel status = AccessTools.Field(typeof(EtgMultiplayerPlugin), "networkSteamStatus").GetValue(mod) as dfLabel;
            dfGUIManager manager = menuPanel == null ? null : menuPanel.GUIManager;
            Vector2 size = manager == null ? Vector2.zero : manager.GetScreenSize();
            Rect slot = Field<Rect>("lobbyBadgeSlot");
            CultureInfo c = CultureInfo.InvariantCulture;
            return " ui=" + (manager == null ? "-" : manager.UIScale.ToString("F3", c))
                + " virtual=" + size.x.ToString("F0", c) + "x" + size.y.ToString("F0", c)
                + " font=" + (title == null || title.Font == null ? "-" : title.Font.FontSize.ToString(c))
                + " statusScale=" + (status == null ? "-" : status.TextScale.ToString("F3", c))
                + " badgeSlot=" + slot.x.ToString("F1", c) + "," + slot.y.ToString("F1", c) + ","
                + slot.width.ToString("F1", c) + "," + slot.height.ToString("F1", c)
                + " members=" + Field<byte>("lobbyMembers");
        }
        catch (Exception e) { return " lobbyMetrics=error:" + e.GetType().Name; }
    }

    private IEnumerator UiNetCaptureFoyer()
    {
        if (!UiNetCaptureMode) yield break;
        yield return UiNetWait(1f);
        yield return WaitForPhotoFrame("ui-foyer");
        CaptureProbeScreenshot(Path.Combine(output, "ui-foyer.png"));
        // #389：前厅页的右上角控件枚举（票面「下一步」第 1 条）。
        UiScanWrite("foyer");
        yield return UiNetWait(UiNetSettleAfterCapture);
        // #389 第二半：把点名控件隐藏一帧再拍一张。「相交」不等于「就是它画的」，碎块消失才算定案。
        // 默认不点名，可见性一个都不改；拍完原样恢复。
        System.Collections.Generic.List<dfControl> foyerHidden = UiHideRequested();
        if (foyerHidden.Count > 0)
        {
            try
            {
                yield return UiNetWait(0.5f);
                yield return WaitForPhotoFrame("ui-foyer-hide");
                CaptureProbeScreenshot(Path.Combine(output, "ui-foyer-hide.png"));
                Log("UINET-HIDE phase=foyer count=" + foyerHidden.Count
                    + " names=" + UiHideNameList(foyerHidden) + UiNetScreen());
                yield return UiNetWait(UiNetSettleAfterCapture);
            }
            finally { UiHideRestore(foyerHidden); }
            Log("UINET-HIDE phase=foyer restored count=" + foyerHidden.Count);
        }
        // #365：前厅里没有 Mod 面板——TickFoyerLobby 每帧以 HideFoyerLobby() 收尾（原生前厅管移动、选角与
        // 入口），UpdateFoyerLobby 自 V47 基线起没有调用者；这里只记下面板确实不在。集结看板在主菜单房间页
        // （ui-lobby-board.png）。
        Log("UINET-CAPTURE stage=foyer" + UiNetScreen() + UiNetFoyerState());
        yield return UiNetWait(0.5f);
    }

    private static string UiNetPauseRow(dfControl row)
    {
        if (row == null) return "row=absent";
        CultureInfo c = CultureInfo.InvariantCulture;
        dfButton button = row as dfButton;
        Rect r = row.GetScreenRect();
        string font = "-", atlas = "-";
        if (button != null && button.Font != null)
            font = button.Font.name + "/" + button.Font.GetType().Name + "/size" + button.Font.FontSize
                + "/tex:" + (button.Font.Material != null && button.Font.Material.mainTexture != null
                    ? button.Font.Material.mainTexture.name : "-");
        if (button != null && button.Atlas != null)
            atlas = button.Atlas.name + "/tex:" + (button.Atlas.Material != null && button.Atlas.Material.mainTexture != null
                ? button.Atlas.Material.mainTexture.name : "-");
        return "row=present visible=" + row.IsVisible + " rect=" + r.x.ToString("F0", c) + "," + r.y.ToString("F0", c)
            + "," + r.width.ToString("F0", c) + "," + r.height.ToString("F0", c)
            + " text=\"" + (button == null ? "" : button.Text) + "\" font=" + font + " atlas=" + atlas
            + " textScale=" + (button == null ? "-" : button.TextScale.ToString("F3", c))
            + " localScale=" + row.transform.localScale.x.ToString("F3", c);
    }

    private string UiNetFoyerState()
    {
        dfControl panel = AccessTools.Field(typeof(EtgMultiplayerPlugin), "foyerLobbyPanel").GetValue(mod) as dfControl;
        return " panelVisible=" + (panel != null && panel.IsVisible) + " collapsed=" + Field<bool>("foyerLobbyCollapsed")
            + " sessionStarted=" + Field<bool>("sessionStarted");
    }

    private IEnumerator UiNetCaptureFloor()
    {
        if (!UiNetCaptureMode) yield break;
        // #364：地牢内不开面板的普通画面（常驻版本角标、HUD 队伍列表与延迟列）。
        yield return UiNetWait(0.5f);
        yield return WaitForPhotoFrame("ui-dungeon");
        CaptureProbeScreenshot(Path.Combine(output, "ui-dungeon.png"));
        yield return UiNetWait(UiNetSettleAfterCapture);
        Log("UINET-CAPTURE stage=dungeon" + UiNetScreen());
        SetUiNetField("panelOpen", true);
        try
        {
            yield return UiNetWait(0.5f);
            yield return WaitForPhotoFrame("ui-panel");
            CaptureProbeScreenshot(Path.Combine(output, "ui-panel.png"));
            yield return UiNetWait(UiNetSettleAfterCapture);
        }
        finally { SetUiNetField("panelOpen", false); }
        Log("UINET-CAPTURE stage=panel" + UiNetScreen());
        yield return Barrier("uinet-motion-on");
        yield return UiNetMotionWindow("on");
        SetUiNetPlayout(false);
        try
        {
            yield return Barrier("uinet-motion-off");
            yield return UiNetMotionWindow("off");
        }
        finally { SetUiNetPlayout(true); }
        yield return Barrier("uinet-motion-done");
        yield return UiNetOutageWindow();
    }

    // #366：链路短时断流取证。只在 ETGM_UINET_OUTAGE_SECONDS>0 时启用（需同时点亮测试劣化层 ETGM_NET_*，
    // 例如 -NetworkProfile Weak80），缺省时第一行就返回，既有运行逐字不变。
    // A 端把测试劣化层的出站丢包率临时设为 100%，N 秒后恢复原值——等同主机→客机整条下行断流。
    // 断流前 A 在本房生成 3 只停用行为、无敌的原版 BulletMan，让 B 屏幕里确有敌人副本；断流后原生抹除。
    // B 在断流期间持续左右移动。判据：B 屏幕内副本一只不少（原规则 3 s 无快照即销毁）、B 本端照常移动、
    // A 在断流期间仍持续收到 B 的姿态（B 的上行没有因为 2 s 收不到下行而静音）。
    private const string UiNetOutageEnemyGuid = "01972dee89fc4404a5c408d50007dad5"; // BulletMan
    private readonly System.Collections.Generic.List<AIActor> uiNetOutageEnemies = new System.Collections.Generic.List<AIActor>();

    private static float UiNetOutageSeconds
    {
        get
        {
            float value;
            return float.TryParse(Environment.GetEnvironmentVariable("ETGM_UINET_OUTAGE_SECONDS"),
                NumberStyles.Float, CultureInfo.InvariantCulture, out value) && value > 0f ? value : 0f;
        }
    }

    private int UiNetLiveEnemyReplicas() { int onScreen; return UiNetLiveEnemyReplicas(out onScreen); }

    private int UiNetLiveEnemyReplicas(out int onScreen)
    {
        onScreen = 0;
        IDictionary states = AccessTools.Field(typeof(EtgMultiplayerPlugin), "enemyStates").GetValue(mod) as IDictionary;
        if (states == null) return -1;
        object[] viewportArgs = new object[] { default(Rect) };
        MethodInfo viewport = AccessTools.Method(typeof(EtgMultiplayerPlugin), "LocalGameplayViewport");
        bool haveViewport = viewport != null && (bool)viewport.Invoke(mod, viewportArgs);
        Rect screen = (Rect)viewportArgs[0];
        int live = 0;
        foreach (object state in states.Values)
        {
            AIActor actor = state == null ? null : AccessTools.Field(state.GetType(), "actor").GetValue(state) as AIActor;
            if (actor == null || actor.gameObject == null) continue;
            live++;
            if (haveViewport && screen.Contains((Vector2)actor.transform.position)) onScreen++;
        }
        return live;
    }

    private IEnumerator UiNetOutageWindow()
    {
        float seconds = UiNetOutageSeconds;
        if (seconds <= 0f) yield break;
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        Check(player != null && player.CurrentRoom != null, "outage window has a local player in a room");
        if (role == "A")
        {
            RoomHandler room = player.CurrentRoom;
            AIActor prefab = EnemyDatabase.GetOrLoadByGuid(UiNetOutageEnemyGuid);
            Check(prefab != null, "outage window loads the native BulletMan prefab");
            GameObject clientBody = UiNetGhost();
            Vector2 anchor = clientBody != null ? (Vector2)clientBody.transform.position : player.CenterPosition;
            for (int i = 0; i < 3; i++)
            {
                IntVector2? cell = room.GetNearestAvailableCell(anchor + new Vector2(-3f + 3f * i, 3f),
                    IntVector2.One * 2, CellTypes.FLOOR);
                Check(cell.HasValue, "outage enemy cell " + i);
                AIActor enemy = AIActor.Spawn(prefab, cell.Value, room, false, AIActor.AwakenAnimationType.Default, false);
                Check(enemy != null && enemy.healthHaver != null, "outage enemy spawned " + i);
                if (enemy.behaviorSpeculator != null) enemy.behaviorSpeculator.enabled = false;
                enemy.healthHaver.IsVulnerable = false;
                enemy.CanDropCurrency = false; enemy.CanDropItems = false;
                uiNetOutageEnemies.Add(enemy);
            }
        }
        yield return Barrier("uinet-outage-spawned");
        int replicasBefore = 0;
        if (role == "B")
        {
            float waitEnd = Time.realtimeSinceStartup + 20f;
            int onScreenBefore = 0;
            while (Time.realtimeSinceStartup < waitEnd && (UiNetLiveEnemyReplicas(out onScreenBefore) < 3 || onScreenBefore < 3))
                yield return null;
            yield return UiNetWait(2f);
            replicasBefore = UiNetLiveEnemyReplicas(out onScreenBefore);
            Log("UINET-OUTAGE role=B armed replicas=" + replicasBefore + " onScreen=" + onScreenBefore);
            Check(replicasBefore >= 3 && onScreenBefore >= 3,
                "client holds the three enemy replicas on its own screen before the outage (" + onScreenBefore + "/" + replicasBefore + ")");
        }
        yield return Barrier("uinet-outage-armed");
        object transport = AccessTools.Field(typeof(EtgMultiplayerPlugin), "udpTransport").GetValue(mod);
        FieldInfo lossField = transport == null ? null : AccessTools.Field(transport.GetType(), "networkEmulationLossPct");
        FieldInfo enabledField = transport == null ? null : AccessTools.Field(transport.GetType(), "networkEmulationEnabled");
        float started = Time.realtimeSinceStartup;
        if (role == "A")
        {
            Check(lossField != null && enabledField != null && (bool)enabledField.GetValue(transport),
                "host outbound test degradation layer is enabled (run with ETGM_NET_* set)");
            int lossBefore = (int)lossField.GetValue(transport);
            lossField.SetValue(transport, 100);
            int ghostMoves = 0, ghostFrames = 0;
            bool haveGhost = false;
            Vector3 lastGhost = Vector3.zero;
            try
            {
                while (Time.realtimeSinceStartup - started < seconds)
                {
                    yield return null;
                    GameObject ghost = UiNetGhost();
                    if (ghost == null) continue;
                    ghostFrames++;
                    Vector3 here = ghost.transform.position;
                    if (haveGhost && (here - lastGhost).sqrMagnitude > 1e-6f) ghostMoves++;
                    lastGhost = here;
                    haveGhost = true;
                }
            }
            finally { lossField.SetValue(transport, lossBefore); }
            Log("UINET-OUTAGE role=A seconds=" + seconds.ToString("F1", CultureInfo.InvariantCulture)
                + " lossBefore=" + lossBefore + " lossRestored=" + lossField.GetValue(transport)
                + " ghostFrames=" + ghostFrames + " ghostMoves=" + ghostMoves);
            Check(ghostMoves >= 10, "host kept receiving the client's pose during the downlink outage (moves=" + ghostMoves + ")");
        }
        else
        {
            long heldBefore = UiNetCounter("enemyReplicasHeldInOutage");
            FieldInfo sinceField = AccessTools.Field(typeof(EtgMultiplayerPlugin), "sinceLastRx");
            int minReplicas = int.MaxValue, minOnScreen = int.MaxValue, localMoves = 0, bodyMissingFrames = 0;
            float maxSilence = 0f;
            Vector3 lastLocal = player.transform.position;
            player.usingForcedInput = true;
            try
            {
                while (Time.realtimeSinceStartup - started < seconds + 1f)
                {
                    float t = Time.realtimeSinceStartup - started;
                    player.forcedInput = new Vector2(((int)(t / UiNetSegmentSeconds)) % 2 == 0 ? 1 : -1, 0f);
                    yield return null;
                    int onScreen;
                    int live = UiNetLiveEnemyReplicas(out onScreen);
                    if (live >= 0 && live < minReplicas) minReplicas = live;
                    if (live >= 0 && onScreen < minOnScreen) minOnScreen = onScreen;
                    float silence = sinceField == null ? -1f : (float)sinceField.GetValue(mod);
                    if (silence > maxSilence) maxSilence = silence;
                    Vector3 local = player.transform.position;
                    if ((local - lastLocal).sqrMagnitude > 1e-6f) localMoves++;
                    lastLocal = local;
                    if (UiNetGhost() == null) bodyMissingFrames++;
                }
            }
            finally
            {
                player.usingForcedInput = false;
                player.forcedInput = Vector2.zero;
            }
            long held = UiNetCounter("enemyReplicasHeldInOutage") - heldBefore;
            Log("UINET-OUTAGE role=B seconds=" + seconds.ToString("F1", CultureInfo.InvariantCulture)
                + " maxSilence=" + maxSilence.ToString("F2", CultureInfo.InvariantCulture)
                + " replicasBefore=" + replicasBefore + " minDuring=" + minReplicas + " minOnScreen=" + minOnScreen
                + " heldTicks=" + held + " localMoves=" + localMoves + " hostBodyMissingFrames=" + bodyMissingFrames);
            Check(maxSilence >= seconds * 0.8f, "the downlink outage actually reached the client (silence="
                + maxSilence.ToString("F2", CultureInfo.InvariantCulture) + "s)");
            Check(minReplicas >= replicasBefore && replicasBefore >= 3,
                "on-screen enemy replicas were held through the outage (" + replicasBefore + " -> min " + minReplicas + ")");
            // The hold only engages once a replica's own 3 s snapshot timeout is reached inside the gap.
            if (seconds >= 3.5f) Check(held > 0, "the product recorded the outage hold (heldTicks=" + held + ")");
            Check(localMoves >= 10, "the client kept moving locally during the outage (moves=" + localMoves + ")");
            Check(bodyMissingFrames == 0, "the host's body stayed on the client's screen through the outage (missing frames="
                + bodyMissingFrames + ")");
        }
        yield return Barrier("uinet-outage-done");
        if (role == "B")
        {
            yield return UiNetWait(3f);
            int after = UiNetLiveEnemyReplicas();
            float silence = (float)AccessTools.Field(typeof(EtgMultiplayerPlugin), "sinceLastRx").GetValue(mod);
            Log("UINET-OUTAGE role=B recovered replicas=" + after + " sinceLastRx="
                + silence.ToString("F2", CultureInfo.InvariantCulture));
            Check(after >= 3 && silence < 1f, "the link and the enemy replicas recovered after the outage");
        }
        yield return Barrier("uinet-outage-recovered");
        if (role == "A")
        {
            foreach (AIActor enemy in uiNetOutageEnemies)
                if (enemy != null) enemy.EraseFromExistence(true);
            uiNetOutageEnemies.Clear();
            yield return UiNetWait(1f);
        }
    }

    private IEnumerator UiNetMotionWindow(string window)
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        Check(player != null, "ui-net motion window has a local player (" + window + ")");
        long interpolatedBefore = UiNetCounter("playoutInterpolatedFrames");
        long extrapolatedBefore = UiNetCounter("playoutExtrapolatedFrames");
        long legacyBefore = UiNetCounter("playoutLegacyFrames");
        StringBuilder trace = new StringBuilder("t\tdt\tghostX\tghostY\tlocalX\tlocalY\tdelay\tlate\n");
        int frames = 0, ghostFrames = 0, flips = 0, localFlips = 0, zeroSteps = 0, snaps = 0, commanded = 0;
        int movingSteps = 0, lastSign = 0, lastLocalSign = 0, lastDirection = 0, clockSamples = 0;
        double speedSum = 0, speedSquares = 0, delaySum = 0, lateSum = 0;
        float maxStep = 0f;
        bool havePrevious = false, haveLocalPrevious = false;
        Vector3 previous = Vector3.zero, localPrevious = Vector3.zero;
        float started = Time.realtimeSinceStartup;
        player.usingForcedInput = true;
        try
        {
            while (true)
            {
                float t = Time.realtimeSinceStartup - started;
                if (t >= UiNetWindowSeconds) break;
                int direction = ((int)(t / UiNetSegmentSeconds)) % 2 == 0 ? 1 : -1;
                if (direction != lastDirection)
                {
                    if (lastDirection != 0) commanded++;
                    lastDirection = direction;
                }
                player.forcedInput = new Vector2(direction, 0f);
                yield return null;
                frames++;
                float dt = Mathf.Max(Time.unscaledDeltaTime, 1e-4f);
                Vector3 local = player.transform.position;
                if (haveLocalPrevious)
                {
                    float localStep = local.x - localPrevious.x;
                    if (Mathf.Abs(localStep) > UiNetFlipStep)
                    {
                        int sign = localStep > 0f ? 1 : -1;
                        if (lastLocalSign != 0 && sign != lastLocalSign) localFlips++;
                        lastLocalSign = sign;
                    }
                }
                localPrevious = local;
                haveLocalPrevious = true;
                GameObject ghost = UiNetGhost();
                float delay = 0f, late = 0f;
                if (UiNetPlayoutClock(out delay, out late))
                {
                    delaySum += delay;
                    lateSum += late;
                    clockSamples++;
                }
                if (ghost == null)
                {
                    havePrevious = false;
                    continue;
                }
                ghostFrames++;
                Vector3 here = ghost.transform.position;
                if (havePrevious)
                {
                    Vector3 step = here - previous;
                    float length = new Vector2(step.x, step.y).magnitude;
                    if (length > 1f) snaps++;
                    else
                    {
                        if (length < 1e-5f) zeroSteps++;
                        else
                        {
                            movingSteps++;
                            double speed = length / dt;
                            speedSum += speed;
                            speedSquares += speed * speed;
                            if (length > maxStep) maxStep = length;
                        }
                        if (Mathf.Abs(step.x) > UiNetFlipStep)
                        {
                            int sign = step.x > 0f ? 1 : -1;
                            if (lastSign != 0 && sign != lastSign) flips++;
                            lastSign = sign;
                        }
                    }
                }
                previous = here;
                havePrevious = true;
                trace.Append(t.ToString("F4", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(dt.ToString("F4", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(here.x.ToString("F4", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(here.y.ToString("F4", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(local.x.ToString("F4", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(local.y.ToString("F4", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(delay.ToString("F4", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(late.ToString("F4", CultureInfo.InvariantCulture)).Append('\n');
            }
        }
        finally
        {
            player.usingForcedInput = false;
            player.forcedInput = Vector2.zero;
        }
        File.WriteAllText(Path.Combine(output, "uinet-motion-" + window + ".tsv"), trace.ToString());
        double meanSpeed = movingSteps == 0 ? 0 : speedSum / movingSteps;
        double variance = movingSteps == 0 ? 0 : Math.Max(0, speedSquares / movingSteps - meanSpeed * meanSpeed);
        long interpolated = UiNetCounter("playoutInterpolatedFrames") - interpolatedBefore;
        long extrapolated = UiNetCounter("playoutExtrapolatedFrames") - extrapolatedBefore;
        long legacy = UiNetCounter("playoutLegacyFrames") - legacyBefore;
        Log("UINET-MOTION role=" + role + " window=" + window
            + " frames=" + frames + " ghostFrames=" + ghostFrames + " commanded=" + commanded
            + " flips=" + flips + " localFlips=" + localFlips + " zeroSteps=" + zeroSteps + " snaps=" + snaps
            + " maxStep=" + maxStep.ToString("F3", CultureInfo.InvariantCulture)
            + " meanSpeed=" + meanSpeed.ToString("F2", CultureInfo.InvariantCulture)
            + " speedCv=" + (meanSpeed <= 0 ? 0 : Math.Sqrt(variance) / meanSpeed).ToString("F3", CultureInfo.InvariantCulture)
            + " delayMs=" + (clockSamples == 0 ? -1 : delaySum * 1000 / clockSamples).ToString("F1", CultureInfo.InvariantCulture)
            + " lateMs=" + (clockSamples == 0 ? -1 : lateSum * 1000 / clockSamples).ToString("F1", CultureInfo.InvariantCulture)
            + " playout=" + interpolated + "/" + extrapolated + "/" + legacy);
        Check(ghostFrames * 2 > frames, "remote teammate body present for most of the " + window + " window ("
            + ghostFrames + "/" + frames + ")");
        Check(window == "on" ? interpolated + extrapolated > 0 : legacy > 0,
            "the " + window + " window drove the intended remote presentation path (playout="
            + interpolated + "/" + extrapolated + "/" + legacy + ")");
    }

    private IEnumerator UiNetCaptureSettlement()
    {
        if (!UiNetCaptureMode) yield break;
        // #364：原生暂停菜单上的版本角标。只在 A 端短暂原生暂停，拍完用原生 ForceUnpause 复原（它清本端时标倍率）。
        if (role == "A" && GameManager.Instance != null)
        {
            GameManager.Instance.Pause();
            try
            {
                yield return UiNetWait(1.5f);
                yield return WaitForPhotoFrame("ui-pause");
                CaptureProbeScreenshot(Path.Combine(output, "ui-pause.png"));
                // #389：暂停页的右上角控件枚举（与打开动画后的实际布局同一时刻）。
                UiScanWrite("pause");
                yield return UiNetWait(UiNetSettleAfterCapture);
                // #389 第二半：同前厅，点名控件隐藏一帧另拍一张，拍完原样恢复。
                System.Collections.Generic.List<dfControl> pauseHidden = UiHideRequested();
                if (pauseHidden.Count > 0)
                {
                    try
                    {
                        yield return UiNetWait(0.5f);
                        yield return WaitForPhotoFrame("ui-pause-hide");
                        CaptureProbeScreenshot(Path.Combine(output, "ui-pause-hide.png"));
                        Log("UINET-HIDE phase=pause count=" + pauseHidden.Count
                            + " names=" + UiHideNameList(pauseHidden) + UiNetScreen());
                        yield return UiNetWait(UiNetSettleAfterCapture);
                    }
                    finally { UiHideRestore(pauseHidden); }
                    Log("UINET-HIDE phase=pause restored count=" + pauseHidden.Count);
                }
                // #365/#19：暂停页右下那块实心灰（与未选中行文字同色 85,85,85）是否来自 Mod 注入的「上传诊断日志」行：
                // 记下该行的屏幕矩形、字体与图集，再把它隐藏一帧另拍一张，拍完原样恢复。只动这一个显示标志。
                dfControl row = AccessTools.Field(typeof(EtgMultiplayerPlugin), "diagnosticRow").GetValue(mod) as dfControl;
                Log("UINET-PAUSE-ROW " + UiNetPauseRow(row) + UiNetScreen());
                if (row != null && row.IsVisible)
                {
                    row.IsVisible = false;
                    try
                    {
                        yield return UiNetWait(0.5f);
                        yield return WaitForPhotoFrame("ui-pause-norow");
                        CaptureProbeScreenshot(Path.Combine(output, "ui-pause-norow.png"));
                        yield return UiNetWait(UiNetSettleAfterCapture);
                    }
                    finally { row.IsVisible = true; }
                    Log("UINET-PAUSE-ROW restored visible=" + row.IsVisible);
                }
            }
            finally { if (GameManager.Instance != null && GameManager.Instance.IsPaused) GameManager.Instance.ForceUnpause(); }
            yield return UiNetWait(1f);
            Log("UINET-CAPTURE stage=pause pausedAfter=" + GameManager.Instance.IsPaused + UiNetScreen());
            Check(!GameManager.Instance.IsPaused, "pause capture restored the native unpaused state");
        }
        yield return Barrier("uinet-settle-ready");
        if (UiNetVictorySettlement)
        {
            if (role == "A")
            {
                MethodInfo victory = AccessTools.Method(typeof(EtgMultiplayerPlugin), "RequestVictorySettlement");
                Check(victory != null, "product victory settlement entry exists");
                victory.Invoke(mod, null);
                Log("UINET-SETTLE victory requested report=" + Field<string>("deathSummaryOpenReport"));
            }
        }
        else
        {
            MethodInfo down = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ForceLocalPlayerDownForSettlement");
            Check(down != null, "product settlement downing entry exists");
            bool downed = (bool)down.Invoke(mod, null);
            Log("UINET-SETTLE downed=" + downed + " report=" + Field<string>("deathSummaryOpenReport"));
            Check(downed, "local player entered the multiplayer downed state for the settlement capture");
        }
        yield return Barrier("uinet-settle-down");
        if (UiNetVictorySettlement)
        {
            // The direct product entry has no native victory book behind it,
            // so the custom settlement page remains the visible result.
            yield return Wait("uinet custom victory page owns settlement", delegate {
                return Field<bool>("settlementVisible") && Field<bool>("settlementFinalized")
                    && !Field<bool>("nativeDeathPageOwnsSettlement");
            }, 40f);
        }
        else
        {
            yield return Wait("uinet native result page owns settlement", delegate {
                return !Field<bool>("settlementVisible") && Field<bool>("settlementFinalized")
                    && Field<long>("deathSummaryPagesSeen") > 0;
            }, 40f);
        }
        yield return UiNetWait(1.5f);
        Log("UINET-SETTLE-BEFORE-PHOTO frame=" + Time.frameCount);
        yield return WaitForPhotoFrame("ui-settlement");
        Log("UINET-SETTLE-AFTER-PHOTO frame=" + Time.frameCount);
        CaptureProbeScreenshot(Path.Combine(output, UiNetVictorySettlement ? "ui-settlement-victory.png" : "ui-settlement.png"));
        Log("UINET-SETTLE-CAPTURED");
        yield return UiNetWait(UiNetSettleAfterCapture);
        string cards = Field<string>("settlementCardReport");
        byte reason = Field<byte>("settlementReason");
        Log("UINET-SETTLE visible=" + Field<bool>("settlementVisible") + " finalized=" + Field<bool>("settlementFinalized")
            + " nativePage=" + Field<bool>("nativeDeathPageOwnsSettlement") + " reason=" + reason
            + " victoryRequested=" + Field<bool>("victorySettlementRequested") + " cards=" + cards + UiNetScreen());
        if (UiNetVictorySettlement)
            Check(Field<bool>("settlementVisible") && !Field<bool>("nativeDeathPageOwnsSettlement"),
                "custom victory page owns the front UI (" + cards + ")");
        else
            Check(!Field<bool>("settlementVisible") && Field<bool>("nativeDeathPageOwnsSettlement"),
                "native result page owns the front UI (" + cards + ")");
        // The native result book is now the front UI; the custom settlement
        // remains a frozen background table for evidence and ACK coverage.
        if (UiNetVictorySettlement)
            Check(reason == 2, "victory settlement carries the host's victory reason on " + role + " (reason=" + reason + ")");
        yield return Barrier("uinet-settle-done");
    }

    private void SetUiNetField(string name, object value)
    {
        AccessTools.Field(typeof(EtgMultiplayerPlugin), name).SetValue(mod, value);
    }

    private void SetUiNetPlayout(bool enabled)
    {
        object entry = AccessTools.Field(typeof(EtgMultiplayerPlugin), "cfgRemotePlayout").GetValue(mod);
        entry.GetType().GetProperty("Value").SetValue(entry, enabled, null);
        Log("UINET-PLAYOUT enabled=" + enabled);
    }

    private long UiNetCounter(string name)
    {
        return Convert.ToInt64(AccessTools.Field(typeof(EtgMultiplayerPlugin), name).GetValue(mod), CultureInfo.InvariantCulture);
    }

    private GameObject UiNetGhost()
    {
        IDictionary ghosts = AccessTools.Field(typeof(EtgMultiplayerPlugin), "ghosts").GetValue(mod) as IDictionary;
        if (ghosts == null) return null;
        foreach (object value in ghosts.Values)
        {
            GameObject ghost = value as GameObject;
            if (ghost != null) return ghost;
        }
        return null;
    }

    private bool UiNetPlayoutClock(out float delay, out float late)
    {
        delay = late = 0f;
        IDictionary peers = AccessTools.Field(typeof(EtgMultiplayerPlugin), "remotePlayers").GetValue(mod) as IDictionary;
        if (peers == null) return false;
        foreach (object peer in peers.Values)
        {
            if (peer == null) continue;
            if (uiNetPeerClockField == null) uiNetPeerClockField = AccessTools.Field(peer.GetType(), "playoutClock");
            object clock = uiNetPeerClockField == null ? null : uiNetPeerClockField.GetValue(peer);
            if (clock == null) continue;
            if (uiNetClockStarted == null)
            {
                Type type = clock.GetType();
                uiNetClockStarted = type.GetProperty("Started");
                uiNetClockDelay = type.GetProperty("Delay");
                uiNetClockLate = type.GetProperty("Lateness");
            }
            if (!(bool)uiNetClockStarted.GetValue(clock, null)) continue;
            delay = (float)uiNetClockDelay.GetValue(clock, null);
            late = (float)uiNetClockLate.GetValue(clock, null);
            return true;
        }
        return false;
    }
}
