using System;
using System.Collections;
using System.Collections.Generic;
using BepInEx.Configuration;
using BepInEx;
using EtgMultiplayer;
using System.Globalization;
using System.Reflection;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private static void NativeMenuKey(dfControl control, KeyCode key, char character)
    {
        dfKeyEventArgs args = (dfKeyEventArgs)Activator.CreateInstance(typeof(dfKeyEventArgs),
            BindingFlags.Instance | BindingFlags.NonPublic, null,
            new object[] { control, key, false, false, false }, CultureInfo.InvariantCulture);
        args.Character = character;
        control.GetType().GetMethod(character == '\0' ? "OnKeyDown" : "OnKeyPress",
            BindingFlags.Instance | BindingFlags.NonPublic).Invoke(control, new object[] { args });
    }

    // 带修饰键的合成按键：与真实 Ctrl+A / Ctrl+V 走同一个 OnKeyDown 入口
    // （dfKeyEventArgs 构造参数是 source, Key, Control, Shift, Alt）。
    private static void NativeMenuControlKey(dfControl control, KeyCode key)
    {
        dfKeyEventArgs args = (dfKeyEventArgs)Activator.CreateInstance(typeof(dfKeyEventArgs),
            BindingFlags.Instance | BindingFlags.NonPublic, null,
            new object[] { control, key, true, false, false }, CultureInfo.InvariantCulture);
        control.GetType().GetMethod("OnKeyDown",
            BindingFlags.Instance | BindingFlags.NonPublic).Invoke(control, new object[] { args });
    }

    // UiSkin 是 internal，夹具跨程序集只能反射；素材解码失败必须让夹具看见。
    private static bool UiSkinReady()
    {
        Type skin = typeof(EtgMultiplayerPlugin).Assembly.GetType("EtgMultiplayer.UiSkin");
        PropertyInfo ready = skin == null ? null
            : skin.GetProperty("Ready", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        return ready != null && (bool)ready.GetValue(null, null);
    }

    private static void NativeAddressText(dfTextbox address, string text)
    {
        address.Focus();
        address.SelectAll();
        foreach (char character in text) NativeMenuKey(address, KeyCode.None, character);
    }

    private bool MenuControlOnScreen(dfControl control)
    {
        Camera camera = control.GUIManager.RenderCamera;
        foreach (Vector3 corner in control.GetCorners())
        {
            Vector3 screen = camera.WorldToScreenPoint(corner);
            if (screen.x < -1f || screen.x > Screen.width + 1f || screen.y < -1f || screen.y > Screen.height + 1f)
                return false;
        }
        dfButton button = control as dfButton;
        return button == null || string.IsNullOrEmpty(button.Text) || button.GetAutosizeWidth() <= button.Width + 2f;
    }

    private static Rect ControlScreenRect(dfControl control)
    {
        Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
        Vector2 max = new Vector2(float.MinValue, float.MinValue);
        foreach (Vector3 corner in control.GetCorners())
        {
            Vector2 point = control.GUIManager.RenderCamera.WorldToScreenPoint(corner);
            min = Vector2.Min(min, point);
            max = Vector2.Max(max, point);
        }
        return new Rect(min.x, min.y, max.x - min.x, max.y - min.y);
    }

    // R13.2：同一页里可见的控件两两不许重叠。夹具以前只量"在不在屏幕上"，所以
    // "地址框压在房间按钮上、连接键和返回键抢同一行"这种叠字能一路过关——用户截图里的就是它。
    private bool MenuControlsDoNotOverlap(dfPanel panel)
    {
        List<dfControl> visible = new List<dfControl>();
        foreach (dfControl control in panel.Controls)
        {
            // EtgmBoard* 是四格大厅的刻意叠层（条带上的盖字底+名字标签），不算布局事故。
            if (control.name != null && control.name.StartsWith("EtgmBoard", StringComparison.Ordinal)) continue;
            if (control.IsVisible && control.Width > 0f && control.Height > 0f) visible.Add(control);
        }
        for (int i = 0; i < visible.Count; i++)
            for (int j = i + 1; j < visible.Count; j++)
            {
                Rect a = ControlScreenRect(visible[i]);
                Rect b = ControlScreenRect(visible[j]);
                if (a.xMin < b.xMax - 1f && b.xMin < a.xMax - 1f
                    && a.yMin < b.yMax - 1f && b.yMin < a.yMax - 1f)
                {
                    Log("MENU OVERLAP " + visible[i].name + " vs " + visible[j].name);
                    return false;
                }
            }
        return true;
    }

    private IEnumerator CaptureNativeMenu(string stage)
    {
        dfPanel panel = Field<dfPanel>("networkMenu");
        if (panel != null && panel.IsVisible)
        {
            // 已知缺陷（2026-09-25 记录，非本轮改动引入）：主菜单路径下这个面板的控件虽然进了
            // dfGUI 的渲染列表、几何与层都与原生控件一致，但实机截图上不成像；同一套面板在
            // 游戏内前厅路径（GameUIRoot.Instance.Manager）正常。这里只留一行证据，不做断言，
            // 免得把既有的渲染问题伪装成通过。要查就从"相机渲染哪份 mesh"这条线继续。
            Log("DIAGPANEL " + stage + " panelVisible=" + panel.IsVisible + " screen="
                + panel.GUIManager.GetScreenSize() + " size=" + panel.Size + " rel=" + panel.RelativePosition
                + " layer=" + panel.gameObject.layer
                + " rendered=" + panel.GUIManager.NumControlsRendered);
            Check(MenuControlOnScreen(panel), stage + " native menu panel stays inside the rendered viewport");
            foreach (dfControl control in panel.Controls)
                if (control.IsVisible)
                    Check(MenuControlOnScreen(control), stage + " native control and text fit: " + control.name);
        }
        yield return Capture(stage);
        dfTextbox address = Field<dfTextbox>("networkAddressInput");
        if (address != null && address.IsVisible)
        {
            yield return new WaitForEndOfFrame();
            Texture2D frame = ScreenCapture.CaptureScreenshotAsTexture(1);
            Vector2 min = new Vector2(Screen.width, Screen.height), max = Vector2.zero;
            foreach (Vector3 corner in address.GetCorners())
            {
                Vector2 point = address.GUIManager.RenderCamera.WorldToScreenPoint(corner);
                min = Vector2.Min(min, point); max = Vector2.Max(max, point);
            }
            int dark = 0, bright = 0;
            Color32[] pixels = frame.GetPixels32();
            for (int y = Mathf.Max(0, (int)min.y + 4); y < Mathf.Min(frame.height, (int)max.y - 4); y++)
                for (int x = Mathf.Max(0, (int)min.x + 4); x < Mathf.Min(frame.width, (int)max.x - 4); x++)
                {
                    Color32 pixel = pixels[y * frame.width + x];
                    if (pixel.r < 80 && pixel.g < 80 && pixel.b < 80) dark++;
                    if (pixel.r > 150 && pixel.g > 150 && pixel.b > 150) bright++;
                }
            UnityEngine.Object.Destroy(frame);
            Check(dark > 40 && bright > 20, stage + " address has readable glyph pixels against a contrasting background");
        }
    }

    private IEnumerator RunLegacyNativeMenuEntry(MainMenuFoyerController menu)
    {
        string[] args = Environment.GetCommandLineArgs();
        Check(Array.IndexOf(args, "-etgm-autohost") < 0 && Array.IndexOf(args, "-etgm-connect") < 0,
            "menu scenario has no CLI autohost or autoconnect");
        Check(!Field<bool>("hosting") && !Field<bool>("HasManualPeer"),
            "the native menu starts without a network role");
        Check(UiSkinReady(), "the pixel UI skin artwork decoded at runtime");
        if (failed) yield break;
        StringTableManager.GungeonSupportedLanguages originalLanguage = GameManager.Options.CurrentLanguage;
        GameManager.Options.CurrentLanguage = role == "B" || role == "D"
            ? StringTableManager.GungeonSupportedLanguages.CHINESE : StringTableManager.GungeonSupportedLanguages.ENGLISH;
        menu.UpdateMainMenuText();
        int width = role == "B" ? 1280 : role == "D" ? 1600 : 960;
        int height = role == "B" ? 720 : role == "C" ? 720 : role == "D" ? 900 : 540;
        Screen.SetResolution(width, height, false);
        menu.XboxLiveButton.DoClick();
        yield return WaitFor("native title reveal", delegate
        {
            return (bool)typeof(MainMenuFoyerController).GetMethod("IsDioramaRevealed", Hidden)
                .Invoke(menu, new object[] { false });
        }, 15f);
        if (failed) yield break;
        if (Field<dfPanel>("networkMenu") != null && Field<dfPanel>("networkMenu").IsVisible)
            mod.GetType().GetMethod("CloseNativeNetworkMenu", Hidden).Invoke(mod, new object[] { true });
        yield return YieldUnscaled(0.3f);
        Check(menu.XboxLiveButton.IsVisible && menu.NewGameButton.IsVisible
            && menu.NewGameButton.RelativePosition.y < menu.XboxLiveButton.RelativePosition.y
            && menu.XboxLiveButton.RelativePosition.y < menu.ControlsButton.RelativePosition.y,
            "native multiplayer appears between New Game and Options");
        Check(MenuControlOnScreen(menu.XboxLiveButton), "native multiplayer entry fits its viewport");
        yield return Capture("menu-main");
        menu.NewGameButton.Focus();
        NativeMenuKey(menu.NewGameButton, KeyCode.DownArrow, '\0');
        Check(menu.XboxLiveButton.HasFocus, "native down navigation selects multiplayer");
        NativeMenuKey(menu.XboxLiveButton, KeyCode.Return, '\0');
        yield return YieldUnscaled(0.2f);
        dfPanel panel = Field<dfPanel>("networkMenu");
        Check(panel != null && panel.IsVisible && dfGUIManager.GetModalControl() == panel,
            "native selection opens the multiplayer submenu");
        if (failed) yield break;
        dfButton host = Field<dfButton>("networkHostButton");
        dfButton join = Field<dfButton>("networkJoinButton");
        dfButton back = Field<dfButton>("networkBackButton");
        Check(join.HasFocus && !menu.NewGameButton.IsVisible, "LAN join owns focus with root buttons hidden");
        yield return CaptureNativeMenu("menu-choices");
        // R13.2：Steam 联机页必须是一张自洽的**房间页**——IP 专用控件（地址标签/地址框/连接键）
        // 在这一页全部隐藏，且同一时刻可见的控件两两不重叠（用户报的截图就是那条重叠）。
        {
            dfButton steamEntry = Field<dfButton>("networkSteamPublicButton");
            Check(steamEntry != null && steamEntry.IsVisible, "home exposes the public directory");
            if (steamEntry != null)
            {
                steamEntry.DoClick();
                yield return YieldUnscaled(0.2f);
                Check(Field<object>("networkMenuView").ToString() == "SteamBrowser", "public tab opens room list");
                back.DoClick();
                yield return YieldUnscaled(0.2f);
                Check(join.HasFocus && host.IsVisible, "directory Back restores home");
                // 单独检查旧房间页和下方的房间预览。
                SetMenuView("Steam");
                yield return YieldUnscaled(0.2f);
                dfButton steamHostRow = Field<dfButton>("networkSteamHostButton");
                dfButton steamJoinRow = Field<dfButton>("networkSteamJoinButton");
                dfLabel steamMembers = Field<dfLabel>("networkSteamMembers");
                dfTextbox steamAddress = Field<dfTextbox>("networkAddressInput");
                dfButton steamConnect = Field<dfButton>("networkConnectButton");
                Check(steamHostRow != null && steamHostRow.IsVisible && steamJoinRow != null && steamJoinRow.IsVisible,
                    "the Steam page shows its own create/invite and join/leave rows");
                Check(steamMembers != null && !steamMembers.IsVisible,
                    "the legacy roster row is retired; the room page renders as the lobby board");
                Check(steamAddress != null && !steamAddress.IsVisible && steamConnect != null && !steamConnect.IsVisible,
                    "the Steam page hides the IP address box and the connect button");
                Check(MenuControlsDoNotOverlap(panel), "the Steam page lays its visible controls out without overlap");
                yield return CaptureNativeMenu("menu-steam");
                // ---- 四格大厅实拍（2026-09-19 二轮）：无 Steam 环境伪造“房间开着”——
                // 直接给 bridge 塞一个伪造的 SteamLobbySession（LobbyReady + 房间号），
                // 断言 dfGUI 行让位、大厅进入展示态，并实拍一张四格大厅。
                {
                    Type sessionType = typeof(EtgMultiplayerPlugin).Assembly.GetType("EtgMultiplayer.SteamLobbySession");
                    Check(sessionType != null, "the lobby session type exists for the board preview");
                    if (sessionType != null)
                    {
                        // steamAvailable=true（否则 bridge 每 5 秒重装桥把伪造对象换掉）；
                        // Phase 用 Idle（LobbyReady 会让 bridge 真的去开 Steam host session）。
                        object fakeLobby = Activator.CreateInstance(sessionType, new object[] { true });
                        sessionType.GetField("currentLobbyId", Hidden).SetValue(fakeLobby, "109775241969001753");
                        sessionType.GetField("<Phase>k__BackingField", Hidden).SetValue(fakeLobby, 1); // Idle
                        typeof(EtgMultiplayerPlugin).GetField("steamLobby", Hidden).SetValue(mod, fakeLobby);
                        SetMenuView("Steam");
                        yield return YieldUnscaled(0.3f);
                        // 三轮重做（2026-09-19）：大厅整页 dfGUI 原生控件——复制按钮、素材条带、
                        // 名字标签；IMGUI 浮层（steamBoardShown）已删除，指针/点击/导航走游戏 UI 栈。
                        dfButton boardCopy = Field<dfButton>("networkSteamCopyButton");
                        Check(boardCopy != null && boardCopy.IsVisible,
                            "the lobby board is native dfGUI with its own copy-room-id button");
                        // 2026-09-24：旧版"素材条带"字段（steamBoardStrip）早已随四格 dfGUI 重做移除，
                        // 夹具这条断言还指着它 ⇒ 一进大厅分支就 NullReferenceException。
                        // 现在检查四格自己的背景控件（下面的假人分支继续验占用格）。
                        dfTextureSprite[] boardSlots = Field<dfTextureSprite[]>("steamBoardSlotBg");
                        Check(UiSkinReady() && boardSlots != null && boardSlots.Length > 0
                            && boardSlots[0].IsVisible && boardSlots[0].Texture != null,
                            "the lobby board renders the four native dfGUI slots");
                        Check(steamHostRow != null && steamHostRow.IsVisible
                            && (steamHostRow.Text.IndexOf("INVITE", StringComparison.Ordinal) >= 0
                                || steamHostRow.Text.IndexOf("邀请", StringComparison.Ordinal) >= 0),
                            "the board turns the steam row into the invite button, got: " + steamHostRow.Text);
                        Check(steamJoinRow != null && steamJoinRow.IsVisible
                            && (steamJoinRow.Text.IndexOf("LEAVE", StringComparison.Ordinal) >= 0
                                || steamJoinRow.Text.IndexOf("离开", StringComparison.Ordinal) >= 0),
                            "the board turns the join row into the leave button, got: " + steamJoinRow.Text);
                        Check(Field<dfLabel>("networkSteamStatus").Text.IndexOf("109775241969001753",
                            StringComparison.Ordinal) >= 0,
                            "the board status row shows the room id, got: "
                                + Field<dfLabel>("networkSteamStatus").Text);
                        // 占用格实拍：走 Debug.SteamBoardFakeJoin 的数据通路（F7/F8 写的就是
                        // steamBoardFakeCount），盖字底必须出现并盖住素材的“等待玩家加入...”原字。
                        {
                            object cfgFake = typeof(EtgMultiplayerPlugin).GetField("cfgDebugFakeJoin", Hidden)
                                .GetValue(mod);
                            cfgFake.GetType().GetProperty("Value").SetValue(cfgFake, true, null);
                            typeof(EtgMultiplayerPlugin).GetField("steamBoardFakeCount", Hidden).SetValue(mod, 2);
                            yield return YieldUnscaled(0.3f);
                            dfTextureSprite[] boardBgs = (dfTextureSprite[])typeof(EtgMultiplayerPlugin)
                                .GetField("steamBoardSlotBg", Hidden).GetValue(mod);
                            Check(boardBgs != null && boardBgs.Length > 1 && boardBgs[0].IsVisible
                                && boardBgs[1].IsVisible,
                                "occupied slots cover the placeholder text with the slot background");
                            string boardStatus = Field<dfLabel>("networkSteamStatus").Text;
                            Check(boardStatus.IndexOf("2/4", StringComparison.Ordinal) >= 0,
                                "the board status counts the fake guests live, got: " + boardStatus);
                            Check(MenuControlsDoNotOverlap(panel),
                                "the lobby board leaves no overlapping dfGUI rows behind");
                            yield return Capture("menu-lobby-board");
                            cfgFake.GetType().GetProperty("Value").SetValue(cfgFake, false, null);
                            typeof(EtgMultiplayerPlugin).GetField("steamBoardFakeCount", Hidden).SetValue(mod, 0);
                            yield return YieldUnscaled(0.2f);
                        }
                        typeof(EtgMultiplayerPlugin).GetField("steamLobby", Hidden).SetValue(mod, null);
                        SetMenuView("Steam");
                        yield return YieldUnscaled(0.2f);
                        Check(steamHostRow.IsVisible && steamJoinRow.IsVisible,
                            "closing the room restores the create/join rows");
                        // ---- 连接失败提示（2026-09-19 用户反馈"P2P 连接失败没有提示"）----
                        // 伪造 Suspended 状态 + 加入页连接中：状态行必须明说失败，而不是永远"正在连接"。
                        {
                            object failedLobby = Activator.CreateInstance(sessionType, new object[] { true });
                            sessionType.GetField("<Phase>k__BackingField", Hidden).SetValue(failedLobby, 10); // Suspended
                            typeof(EtgMultiplayerPlugin).GetField("steamLobby", Hidden).SetValue(mod, failedLobby);
                            typeof(EtgMultiplayerPlugin).GetField("steamJoining", Hidden).SetValue(mod, true);
                            SetMenuView("Connecting");
                            yield return YieldUnscaled(0.3f);
                            string status = Field<dfLabel>("networkMenuStatus").Text;
                            Check(status.IndexOf("连接失败", StringComparison.Ordinal) >= 0
                                || status.IndexOf("CONNECTION FAILED", StringComparison.Ordinal) >= 0,
                                "the connecting page states the p2p failure, got: " + status);
                            typeof(EtgMultiplayerPlugin).GetField("steamJoining", Hidden).SetValue(mod, false);
                            typeof(EtgMultiplayerPlugin).GetField("steamLobby", Hidden).SetValue(mod, null);
                            SetMenuView("Steam");
                            yield return YieldUnscaled(0.2f);
                        }
                    }
                }
                back.DoClick();
                yield return YieldUnscaled(0.2f);
                Check(host.IsVisible && join.HasFocus && panel.IsVisible,
                    "leaving the Steam page returns to the choose rows");
            }
        }
        NativeMenuKey(join, KeyCode.DownArrow, '\0');
        Check(host.HasFocus, "native navigation reaches Quick Host");
        NativeMenuKey(host, KeyCode.UpArrow, '\0');
        Check(join.HasFocus, "native navigation reaches Join Game");
        NativeMenuKey(join, KeyCode.Return, '\0');
        yield return YieldUnscaled(0.5f);
        dfTextbox address = Field<dfTextbox>("networkAddressInput");
        dfButton connect = Field<dfButton>("networkConnectButton");
        Check(address.HasFocus && address.IsVisible, "native address focus survives main-menu updates");
        Check(MenuControlsDoNotOverlap(panel), "the join page lays its visible controls out without overlap");
        Check(address.Atlas[address.SelectionSprite] != null && address.Atlas[address.BackgroundSprite] != null,
            "textbox has actual caret, selection and background assets");
        // 剪贴板兜底（2026-09-19）：dfGUI 自带的 dfClipboardHelper 反射在部分环境静默失效，
        // 产品现在在 OnKeyDown 里抢在基类之前直读系统剪贴板。这里先验证往返，再用与真实
        // 按键完全相同的入口合成 Ctrl+A / Ctrl+V，最后验证换行/控制字符被清洗。
        string savedClipboard = ClipboardBridge.GetText();
        ClipboardBridge.SetText("127.0.0.1:19000");
        Check(ClipboardBridge.GetText() == "127.0.0.1:19000",
            "the clipboard bridge roundtrips text for the address box");
        NativeMenuControlKey(address, KeyCode.A);
        NativeMenuControlKey(address, KeyCode.V);
        Check(address.Text == "127.0.0.1:19000",
            "Ctrl+V pastes the system clipboard into the address box, got: " + address.Text);
        ClipboardBridge.SetText("7777\r\njunk\u0007");
        // 去重按“帧+键”：真实游戏里同帧双触发只发生在一次物理按键（poll+OnKeyPress），
        // 合成连按同一个键必须换帧，否则会被去重吃掉。
        yield return null;
        NativeMenuControlKey(address, KeyCode.V);
        Check(address.Text == "127.0.0.1:190007777junk",
            "pasted newline and control characters are stripped, got: " + address.Text);
        // 真实链路（2026-09-19 用户报"复制粘贴没用"）：本构建 dfGUI 的 KeyDown 组合键分发
        // 没有调用方，真实按键走 processKeyboard 的 OnKeyPress 控制字符——Ctrl+V='\x16'、
        // Ctrl+C='\x03'。用与真实按键相同的入口再回归一遍。
        yield return null;
        NativeMenuControlKey(address, KeyCode.A);
        NativeMenuKey(address, KeyCode.C, '\x03');
        Check(ClipboardBridge.GetText() == "127.0.0.1:190007777junk",
            "Ctrl+C copies the selected address through the real OnKeyPress path, got: "
                + ClipboardBridge.GetText());
        ClipboardBridge.SetText("9999");
        NativeMenuKey(address, KeyCode.V, '\x16');
        Check(address.Text == "9999",
            "Ctrl+V pastes through the real OnKeyPress control-character path, got: " + address.Text);
        ClipboardBridge.SetText(savedClipboard);
        dfList<dfRenderData> textBuffers = ((IDFMultiRender)address).RenderMultiple();
        Check(textBuffers.Count > 1 && textBuffers[1].Material == address.Font.Material,
            "native textbox glyphs render from the font material, not its solid background texture");
        NativeAddressText(address, "127.0.0.1:0x");
        NativeMenuKey(address, KeyCode.Backspace, '\0');
        Check(address.Text == "127.0.0.1:0", "native textbox typing and backspace edit the host address");
        NativeMenuKey(address, KeyCode.Return, '\0');
        yield return YieldUnscaled(0.2f);
        // 加入页状态行现在常驻一条 Ctrl+V 提示，"非空"不再能证明错误可见——必须真的是错误文案。
        string invalidStatus = Field<dfLabel>("networkMenuStatus").Text;
        Check((invalidStatus.IndexOf("Invalid", StringComparison.Ordinal) >= 0
                || invalidStatus.IndexOf("无效", StringComparison.Ordinal) >= 0)
            && !Field<bool>("HasManualPeer") && Foyer.DoMainMenu,
            "invalid port is visible in the menu without changing scenes or connecting, got: " + invalidStatus);
        yield return CaptureNativeMenu("menu-invalid-address");
        NativeMenuKey(address, KeyCode.Escape, '\0');
        yield return null;
        Check(host.IsVisible && join.HasFocus && panel.IsVisible, "one Escape returns from address to lobby home");
        back.DoClick();
        Log("MENU BACK immediate view=" + Field<object>("networkMenuView") + " active=" + dfGUIManager.ActiveControl
            + " entry=" + menu.XboxLiveButton.HasFocus + " panel=" + panel.IsVisible + " root=" + menu.NewGameButton.IsVisible);
        yield return null;
        Log("MENU BACK next-frame view=" + Field<object>("networkMenuView") + " active=" + dfGUIManager.ActiveControl
            + " entry=" + menu.XboxLiveButton.HasFocus + " panel=" + panel.IsVisible + " root=" + menu.NewGameButton.IsVisible);
        yield return Capture("menu-back");
        Check(menu.XboxLiveButton.HasFocus && menu.NewGameButton.IsVisible && !panel.IsVisible,
            "native Back restores the original main menu and focus");
        menu.XboxLiveButton.DoClick();
        yield return null;
        Check(Field<dfPanel>("networkMenu") == panel, "native menu reopen does not duplicate controls");
        if (failed) yield break;
        if (role == "A") host.DoClick();
        else
        {
            join.DoClick();
            yield return null;
            if (role == "B")
            {
                NativeAddressText(address, "127.0.0.1:18999");
                connect.DoClick();
                yield return WaitFor("native missing-host timeout feedback", delegate
                {
                    string status = Field<dfLabel>("networkMenuStatus").Text;
                    return status == "NO RESPONSE FROM HOST" || status == "\u4e3b\u673a\u6682\u65e0\u54cd\u5e94";
                }, 12f);
                if (failed) yield break;
                Check(Foyer.DoMainMenu && !Field<bool>("sessionStarted") && back.HasFocus,
                    "unreachable host keeps the player in a cancellable native menu");
                yield return CaptureNativeMenu("menu-host-timeout");
                back.DoClick();
                yield return null;
                Check(address.IsEnabled && address.HasFocus && !Field<bool>("HasManualPeer"),
                    "Cancel stops the connection attempt and returns to editable address");
            }
            string target = Argument(args, "-etgm-menu-target");
            NativeAddressText(address, target);
            Check(address.Text == target, "native textbox contains the actual test host address");
            NativeMenuKey(address, KeyCode.Return, '\0');
            Check(Field<bool>("HasManualPeer") && Foyer.DoMainMenu,
                "native Connect begins the UDP handshake before entering character selection");
        }
        yield return WaitFor("successful native network menu character transition", delegate
        {
            return !Foyer.DoMainMenu && !panel.IsVisible && Foyer.Instance != null
                && Foyer.Instance.CurrentSelectedCharacterFlag != null;
        }, 25f);
        if (failed) yield break;
        Check(!dfGUIManager.ModalStackContainsControl(panel), "character selection releases multiplayer modal focus");
        Check(role == "A" ? Field<bool>("hosting") : Field<byte>("mySlot") > 0,
            "native menu assigned the requested network role through the actual transport");
        // ---- key settings: the NATIVE options menu exposes rebindable keys ----
        {
            FullOptionsMenuController options = GameUIRoot.Instance.PauseMenuPanel
                .GetComponent<PauseMenuController>().OptionsMenu;
            Check(options != null && options.TabKeyboardBindings != null,
                "the native options menu exposes the keyboard bindings tab");
            MethodInfo addRows = typeof(EtgMultiplayerPlugin).GetMethod("AddMultiplayerKeyBindingRows", BindingFlags.Instance | BindingFlags.Public);
            Check(addRows != null, "the native options menu has a multiplayer key row builder");
            if (options != null && options.TabKeyboardBindings != null && addRows != null)
            {
                // Open the real options menu: the row builder runs on the
                // active hierarchy exactly as it does for a player.
                options.IsVisible = true;
                yield return YieldUnscaled(0.5f);
                options.IsVisible = false;
                KeyboardBindingMenuOption[] rows =
                    options.TabKeyboardBindings.GetComponentsInChildren<KeyboardBindingMenuOption>(true);
                bool panelRow = false, shareRow = false;
                foreach (KeyboardBindingMenuOption row in rows)
                {
                    if (row == null) continue;
                    if (row.name == "EtgmKeyBindingRow_panel")
                        panelRow = row.KeyButton.Text == "F9";
                    else if (row.name == "EtgmKeyBindingRow_share")
                        shareRow = row.KeyButton.Text == "F";
                }
                Check(panelRow, "the native keyboard bindings tab lists the multiplayer panel key");
                Check(shareRow, "the native keyboard bindings tab lists the equipment share key");

                MethodInfo commit = typeof(EtgMultiplayerPlugin).GetMethod("CommitRebindKey", Hidden);
                Check(commit != null, "the native key rows commit through a rebinding entry point");
                if (commit != null)
                {
                    FieldInfo shareKey = typeof(EtgMultiplayerPlugin).GetField("cfgShareKey", Hidden);
                    KeyCode before = ((ConfigEntry<KeyCode>)shareKey.GetValue(mod)).Value;
                    commit.Invoke(mod, new object[] { 1, KeyCode.G });
                    Check(((ConfigEntry<KeyCode>)shareKey.GetValue(mod)).Value == KeyCode.G,
                        "committing a rebind updates the share key binding");
                    Check(System.IO.File.ReadAllText(System.IO.Path.Combine(Paths.ConfigPath,
                        "com.local.etg.multiplayer.cfg")).Contains("ShareKey = G"),
                        "the rebound key persists to the config file");
                    commit.Invoke(mod, new object[] { 0, KeyCode.Escape });
                    Check(((ConfigEntry<KeyCode>)typeof(EtgMultiplayerPlugin)
                            .GetField("cfgToggleKey", Hidden).GetValue(mod)).Value == KeyCode.F9,
                        "Esc cancels a rebind without changing the binding");
                    // Refresh the rows as a real rebind would and restore.
                    typeof(EtgMultiplayerPlugin).GetMethod("RefreshMultiplayerKeyRows", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(mod, null);
                    foreach (KeyboardBindingMenuOption row in rows)
                        if (row != null && row.name == "EtgmKeyBindingRow_share")
                            Check(row.KeyButton.Text == "G",
                                "the native key row shows the rebound key");
                    ((ConfigEntry<KeyCode>)shareKey.GetValue(mod)).Value = before;
                    mod.Config.Save();
                    typeof(EtgMultiplayerPlugin).GetMethod("RefreshMultiplayerKeyRows", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(mod, null);
                }
            }
        }
        GameManager.Options.CurrentLanguage = originalLanguage;
        Screen.SetResolution(960, 540, false);
    }
}
