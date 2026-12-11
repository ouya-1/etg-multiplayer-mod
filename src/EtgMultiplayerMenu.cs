using System;
using System.Collections.Generic;
using System.Net;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public sealed class NetworkAddressTextbox : dfTextbox, IDFMultiRender
    {
        private int editFrame = -1;
        private KeyCode editKey;
        private KeyCode heldEditKey;
        private float nextEditRepeat;

        public override void Update()
        {
            base.Update();
            if (dfGUIManager.ActiveControl != this || !IsVisible || !IsEnabled || ReadOnly)
            {
                heldEditKey = KeyCode.None;
                return;
            }
            // dfInputManager discards '\b'; very short presses may only survive in inputString.
            bool backspaceText = Input.inputString.IndexOf('\b') >= 0;
            KeyCode key = Input.GetKey(KeyCode.Backspace) || backspaceText ? KeyCode.Backspace
                : Input.GetKey(KeyCode.Delete) ? KeyCode.Delete : KeyCode.None;
            if (key == KeyCode.None) { heldEditKey = key; return; }
            bool first = heldEditKey != key;
            if (first || backspaceText || Time.unscaledTime >= nextEditRepeat)
            {
                ApplyEditKey(key, Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl));
                nextEditRepeat = Time.unscaledTime + (first ? 0.4f : 0.05f);
            }
            heldEditKey = key;
        }

        internal bool ApplyEditKey(KeyCode key, bool control)
        {
            if (key != KeyCode.Backspace && key != KeyCode.Delete) return false;
            if (ReadOnly || !IsEnabled) return false;
            if (editFrame == Time.frameCount && editKey == key) return true;
            editFrame = Time.frameCount;
            editKey = key;
            if (SelectionLength > 0)
            {
                ExpandSelection(SelectionStart, SelectionEnd);
                DeleteSelection();
            }
            else
            {
                int cursor = CursorIndex;
                if (control)
                {
                    if (cursor > 0 && cursor < text.Length && char.IsSurrogatePair(text, cursor - 1))
                        CursorIndex += key == KeyCode.Backspace ? 1 : -1;
                    if (key == KeyCode.Backspace) DeletePreviousWord(); else DeleteNextWord();
                }
                else if (ExpandSelection(key == KeyCode.Backspace ? Math.Max(0, cursor - 1) : cursor,
                    key == KeyCode.Delete ? Math.Min(text.Length, cursor + 1) : cursor)) DeleteSelection();
                else if (key == KeyCode.Backspace) DeletePreviousChar(); else DeleteNextChar();
            }
            return true;
        }

        private bool ExpandSelection(int start, int end)
        {
            int originalStart = start, originalEnd = end;
            ExpandSurrogatePairSelection(text, ref start, ref end);
            if (start == originalStart && end == originalEnd) return false;
            SelectionEnd = end;
            SelectionStart = start;
            return true;
        }

        private static void ExpandSurrogatePairSelection(string value, ref int start, ref int end)
        {
            if (start > 0 && start < value.Length && char.IsSurrogatePair(value, start - 1)) start--;
            if (end > 0 && end < value.Length && char.IsSurrogatePair(value, end - 1)) end++;
        }

        internal void PrepareInsertion()
        {
            if (SelectionLength > 0) ExpandSelection(SelectionStart, SelectionEnd);
            else if (CursorIndex > 0 && CursorIndex < text.Length
                && char.IsSurrogatePair(text, CursorIndex - 1)) CursorIndex--;
        }

        internal string SelectedTextWithSurrogatePairs()
        {
            int start = SelectionStart, end = SelectionEnd;
            ExpandSurrogatePairSelection(text, ref start, ref end);
            return text.Substring(start, end - start);
        }

        public new void PasteAtCursor(string value)
        {
            PrepareInsertion();
            if (!HasSurrogate(text) && !HasSurrogate(value))
            {
                base.PasteAtCursor(value);
                return;
            }
            DeleteSelection();
            int cursor = CursorIndex;
            System.Text.StringBuilder insertion = new System.Text.StringBuilder();
            foreach (char character in value)
                if (character >= ' ') insertion.Append(character);
            string next = text.Substring(0, cursor) + insertion.ToString() + text.Substring(cursor);
            int length = Math.Min(MaxLength, next.Length);
            if (length > 0 && char.IsHighSurrogate(next[length - 1])) length--;
            text = next.Substring(0, length);
            CursorIndex = cursor + insertion.Length;
            OnTextChanged();
            Invalidate();
        }

        private static bool HasSurrogate(string value)
        {
            foreach (char character in value) if (char.IsSurrogate(character)) return true;
            return false;
        }

        public new dfList<dfRenderData> RenderMultiple()
        {
            dfList<dfRenderData> buffers = base.RenderMultiple();
            // Native bitmap textboxes otherwise use the background atlas for glyphs.
            if (buffers != null && buffers.Count > 1 && Font != null) buffers[1].Material = Font.Material;
            return buffers;
        }

        // dfGUI 的组合键 KeyDown 分发（dfInputManager.processKeyEvent）在本构建**没有调用方**；
        // 真实游戏里键盘唯一到达控件的通路是 processKeyboard() 派发的 OnKeyPress，而 Ctrl 组合键
        // 在那里以 ASCII 控制字符出现（Ctrl+V='\x16'、C='\x03'、X='\x18'、A='\x01'）。
        // 基类 dfTextbox 只在 OnKeyDown 里处理组合键且走失效的 dfClipboardHelper——所以真机
        // Ctrl+V/C/X/A 什么都不发生（2026-09-19 用户实测）。这里两层都接管，执行体统一进
        // 插件的 AddressClipboardShortcut（Win32 剪贴板 + 帧号去重）。
        public override void OnKeyPress(dfKeyEventArgs args)
        {
            EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
            if (args != null && plugin != null && plugin.AddressClipboardShortcut(this, args.Character))
            {
                args.Use();
                return;
            }
            if (args != null && !args.Used && !ReadOnly && !char.IsControl(args.Character))
                PrepareInsertion();
            base.OnKeyPress(args);
        }

        public override void OnKeyDown(dfKeyEventArgs args)
        {
            if (args != null && ApplyEditKey(args.KeyCode, args.Control))
            {
                args.Use();
                return;
            }
            EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
            if (args != null && !ReadOnly && plugin != null)
            {
                char kind = args.Control ? (args.KeyCode == KeyCode.V ? '\x16'
                    : args.KeyCode == KeyCode.A ? '\x01'
                    : args.KeyCode == KeyCode.C ? '\x03'
                    : args.KeyCode == KeyCode.X ? '\x18' : '\0')
                    : args.Shift && args.KeyCode == KeyCode.Insert ? '\x16' : '\0';
                if (kind != '\0' && plugin.AddressClipboardShortcut(this, kind))
                {
                    args.Use();
                    return;
                }
            }
            base.OnKeyDown(args);
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private enum NetworkMenuView { Closed, Choose, Steam, SteamCreate, SteamBrowser, Join, Connecting }
        private MainMenuFoyerController networkMainMenu;
        private dfPanel networkMenu;
        private dfLabel networkMenuTitle, networkAddressLabel, networkMenuStatus;
        private dfButton networkHostButton, networkJoinButton, networkConnectButton, networkBackButton;
        private dfButton networkReconnectButton, networkContinueHostButton;
        private dfTextbox networkAddressInput;
        // R13（计划 16.2 第 1 条）：Steam 入口是**加**在 IP 入口旁边的，不是替换它。
        private dfButton networkSteamHostButton, networkSteamJoinButton, networkSteamButton;
        private dfButton networkSteamStartButton;
        private dfLabel networkSteamStatus;
        private dfButton networkSteamBrowseButton, networkSteamCreateButton;
        private dfButton networkSteamPublicButton, networkSteamFriendsButton;
        private NetworkAddressTextbox networkSteamRoomNameInput;
        private dfButton[] networkSteamRoomRows;
        // R13.2：Steam 页是一张**房间页**（状态 + 成员 + 邀请/加入/离开），成员列表单独一行；
        // 之前这一页只借了几行按钮，地址框与连接键留在原地和它们叠在一起（用户报的截图）。
        private dfLabel networkSteamMembers;
        // 复制房间号：Steam 房间号 19 位数字没法口述/手抄，一键进系统剪贴板。
        // 它是四格大厅的一颗 dfGUI 按钮（2026-09-19 起大厅整页原生控件）；
        // 剪贴板写不进时 ClipboardBridge 以 Win32 为准重试（Unity setter 静默不生效）。
        private dfButton networkSteamCopyButton;
        private float steamBoardCopyFeedbackUntil;
        private bool steamRoomPageOpen;
        private bool steamJoining;
        private bool browserCreatingRoom;
        private bool connectionFromBrowser;
        private string steamJoinLobbyTarget = "";
        // Steam P2P 连接页的超时：打洞+握手+元数据校验比 IP 直连慢，20 秒后明说超时
        // （而不是像旧版那样永远显示"正在连接"）。
        private const float SteamJoinTimeoutSeconds = 20f;
        private Material networkInputMaterial;
        private NetworkMenuView networkMenuView;
        private float networkConnectStarted, networkConnectedAt = -1f;
        private int networkMenuBackFrame = -1;
        private PauseMenuController configuredPauseMenu;
        private bool leavingSession;

        private void InstallNetworkMenuHooks(Harmony harmony)
        {
            foreach (string name in new string[] { "FixButtonPositions", "UpdateMainMenuText", "InitializeMainMenu" })
                harmony.Patch(AccessTools.Method(typeof(MainMenuFoyerController), name),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("NetworkMenuLayoutPostfix")));
            harmony.Patch(AccessTools.Method(typeof(MainMenuFoyerController), "SignInToPlatform"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("NetworkMenuSelectedPrefix")));
            harmony.Patch(AccessTools.Method(typeof(MainMenuFoyerController), "Update"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("NetworkMenuUpdatePrefix")));
            harmony.Patch(AccessTools.Method(typeof(MainMenuFoyerController), "DisableMainMenu"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("NetworkMenuDisabledPrefix")));
            harmony.Patch(AccessTools.Method(typeof(PauseMenuController), "Start"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("PauseMenuStartedPostfix")));
            harmony.Patch(AccessTools.Method(typeof(PauseMenuController), "DoExitToMainMenu"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("PauseRoomExitPrefix")));
            harmony.Patch(AccessTools.Method(typeof(PauseMenuController), "DoQuickRestart"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("PauseQuickRestartPrefix")));
            InstallResultRestartHooks(harmony);
            InstallPersonalGunSelectHooks(harmony);
            InstallPersonalPauseHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(SteamManager), "Awake"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "SteamManagerAwakePostfix"));
            LogBoth("Native multiplayer menu installed below New Game; pause leave hook installed.");
        }

        private static bool UiLanguageIsChinese()
        {
            return GameManager.Options == null
                || GameManager.Options.CurrentLanguage == StringTableManager.GungeonSupportedLanguages.CHINESE;
        }

        private static bool lastUiLanguageEn;
        private static bool uiLanguageInitialized;

        private static void SyncUiLanguageState()
        {
            bool wantEn = !UiLanguageIsChinese();
            if (!uiLanguageInitialized || wantEn != lastUiLanguageEn)
            {
                bool changed = uiLanguageInitialized && wantEn != lastUiLanguageEn;
                uiLanguageInitialized = true;
                lastUiLanguageEn = wantEn;
                AppDomain.CurrentDomain.SetData("ETGM_UI_EN", wantEn ? bool.TrueString : null);
                if (changed && Instance != null)
                {
                    Instance.keyConflictScanAt = 0f;
                    Instance.settlementView = null;
                }
            }
        }

        private static string MenuText(string english, string chinese)
        {
            return AppDomain.CurrentDomain.GetData("ETGM_UI_EN") != null ? english : chinese;
        }

        // 用户要求（2026-09-24）：面板按游戏画面等比缩放即可——设计基准 1280×720，
        // 缩放因子就是 min(画面宽/基准宽, 画面高/基准高)，不做任何自定义阈值或特殊分支。
        private const float PanelDesignWidth = 1280f;
        private const float PanelDesignHeight = 720f;

        private static float PanelLayoutScale(Vector2 screen)
        {
            if (screen.x <= 0f || screen.y <= 0f) return 1f;
            return Mathf.Max(0.25f, Mathf.Min(screen.x / PanelDesignWidth, screen.y / PanelDesignHeight));
        }

        private float reopenNetworkMenuAt = -1f;
        private bool reopenNetworkMenuAfterLeave;

        // Wait for the native title scene before taking over its menu.
        private void TickReopenNetworkMenu()
        {
            if (!reopenNetworkMenuAfterLeave || !Foyer.DoMainMenu) return;
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            if (menu == null || GameManager.Instance == null || GameManager.Instance.IsLoadingLevel) return;
            if (Time.unscaledTime < reopenNetworkMenuAt) return;
            try
            {
                if (!(bool)AccessTools.Field(typeof(MainMenuFoyerController), "Initialized").GetValue(menu)
                    || menu.NewGameButton == null) return;
                dfGUIManager gui = menu.NewGameButton.GUIManager;
                if (gui == null || !gui.enabled || gui.RenderCamera == null || !gui.RenderCamera.enabled) return;
                bool revealed = (bool)AccessTools.Method(typeof(MainMenuFoyerController), "IsDioramaRevealed")
                    .Invoke(menu, new object[] { true });
                if (!revealed) return;
                OpenNativeNetworkMenu(menu);
                reopenNetworkMenuAfterLeave = false;
                reopenNetworkMenuAt = -1f;
                LogBoth("Returned to the multiplayer menu after leaving the session.");
            }
            catch (Exception e)
            {
                reopenNetworkMenuAt = Time.unscaledTime + 1f;
                LogBoth("Reopen multiplayer menu failed: " + e.Message);
            }
        }

        public static void PauseMenuStartedPostfix(PauseMenuController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __instance.ExitToMainMenuButton == null) return;
            plugin.configuredPauseMenu = __instance;
            plugin.TickPauseMenuLabel();
        }

        public static bool PauseRoomExitPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || (!plugin.sessionStarted && !plugin.HasManualPeer && !plugin.hosting))
                return true;
            plugin.LeaveMultiplayerToMainMenu();
            return false;
        }

        public static bool PauseQuickRestartPrefix(PauseMenuController __instance)
        {
            return PrepareMenuQuickRestart(__instance.QuickRestartButton);
        }

        private static dfButton FirstFontedPauseRow(PauseMenuController menu, dfButton fallback)
        {
            dfButton[] all = new dfButton[] { menu.ReturnToGameButton, menu.BestiaryButton,
                menu.OptionsButton, menu.QuickRestartButton, menu.ExitToMainMenuButton, menu.QuitGameButton };
            foreach (dfButton button in all)
                if (button != null && button.Font != null) return button;
            return fallback != null && fallback.Font != null ? fallback : null;
        }

        private void TickPauseMenuLabel()
        {
            if (configuredPauseMenu == null || configuredPauseMenu.ExitToMainMenuButton == null) return;
            if (sessionStarted || HasManualPeer || hosting)
            {
                configuredPauseMenu.ExitToMainMenuButton.Text = hosting && !IsClient
                    ? MenuText("DISBAND ROOM", "解散房间")
                    : MenuText("LEAVE ROOM", "退出房间");
                configuredPauseMenu.ExitToMainMenuButton.Enable();
                // Native single-player Breach disables this entry and skips it in navigation.
                UIKeyControls keys = configuredPauseMenu.ExitToMainMenuButton.GetComponent<UIKeyControls>();
                if (keys != null)
                {
                    if (keys.up != null && keys.up.GetComponent<UIKeyControls>() != null)
                        keys.up.GetComponent<UIKeyControls>().down = configuredPauseMenu.ExitToMainMenuButton;
                    if (keys.down != null && keys.down.GetComponent<UIKeyControls>() != null)
                        keys.down.GetComponent<UIKeyControls>().up = configuredPauseMenu.ExitToMainMenuButton;
                }
            }
        }

        private void LeaveMultiplayerToMainMenu()
        {
            LeaveMultiplayerToMainMenuInternal(false);
        }

        private void LeaveMultiplayerToMainMenuInternal(bool skipRewardAckWait)
        {
            if (!skipRewardAckWait && hosting && !IsClient)
            {
                int unconfirmed;
                if (HasPendingCoopPastRewardAcks(out unconfirmed))
                {
                    if (coopPastExitWaitRoutine == null)
                        coopPastExitWaitRoutine = StartCoroutine(WaitCoopPastRewardsThenExitCR(false));
                    return;
                }
            }
            if (leavingSession) return;
            leavingSession = true;
            bool deferredTeardown = false;
            try
            {
                if (!FlushRecoveryWrites(true, true))
                {
                    LogBoth("Cannot leave multiplayer before recovery writes complete; session retained.");
                    return;
                }
                reopenNetworkMenuAfterLeave = true;
                LogBoth("Leaving multiplayer session by pause-menu request.");
                // V-1 遗留①：主动退出同样把全帧序列落盘（开关关闭时是空操作）。
                DumpFrameSeries();
                if (hosting && !IsClient)
                {
                    byte[] leave = BuildPacket(MsgLeaveSession, 0, Vector3.zero);
                    foreach (Peer peer in peers.Values)
                        if (peer.assignedSlot > 0 && peer.handle.IsValid)
                            for (int attempt = 0; attempt < NativeLeaveSendCount; attempt++)
                                SendTo(leave, peer.handle);
                }
                else if (IsClient && HasManualPeer)
                {
                    byte[] clientLeave = BuildPacket(MsgLeaveSession, 0, Vector3.zero);
                    for (int attempt = 0; attempt < NativeLeaveSendCount; attempt++)
                        SendTo(clientLeave, manualPeer);
                    LogBoth("Pause-menu save-and-exit: MsgLeaveSession to host x"
                        + NativeLeaveSendCount + " (client leave path).");
                }
                bool clearRunMidGameSave = sessionStarted || settlementPending || settlementFinalized
                    || myFloor > 0 || hostFloorCounter > 0;
                bool useSteamFlushDelay = SteamHasLobby
                    || activeTransportKind == TransportKind.Steam
                    || activeTransportKind == TransportKind.Hybrid;
                if (useSteamFlushDelay && isActiveAndEnabled)
                {
                    localSessionLeftNatively = true;
                    if (steamSocketsTransport != null)
                        try { steamSocketsTransport.FlushFrame(); } catch { }
                    deferredTeardown = true;
                    StartCoroutine(FinishLeaveMultiplayerAfterFlushCR(clearRunMidGameSave));
                    return;
                }
                FinishLeaveMultiplayerTeardown(clearRunMidGameSave);
            }
            catch (Exception e) { LogBoth("Leave multiplayer cleanup failed: " + e); }
            finally { if (!deferredTeardown) leavingSession = false; }
        }

        private System.Collections.IEnumerator FinishLeaveMultiplayerAfterFlushCR(bool clearRunMidGameSave)
        {
            try
            {
                float until = Time.realtimeSinceStartup + 0.15f;
                while (Time.realtimeSinceStartup < until)
                {
                    if (steamSocketsTransport != null)
                        try { steamSocketsTransport.FlushFrame(); } catch { }
                    yield return null;
                }
                try
                {
                    FinishLeaveMultiplayerTeardown(clearRunMidGameSave);
                }
                catch (Exception e)
                {
                    LogBoth("Leave multiplayer cleanup failed: " + e);
                }
            }
            finally
            {
                localSessionLeftNatively = false;
                leavingSession = false;
            }
        }

        private void FinishLeaveMultiplayerTeardown(bool clearRunMidGameSave)
        {
            ReleaseRecoveryProtection();
            // R13（计划 16.3）：退出联机时把 Steam lobby 与 P2P 一起放掉（幂等），
            // 但**不**碰游戏自己的 Steam runtime。
            ResetSequentialPastQueue();
            ResetLocalSessionState();
            if (clearRunMidGameSave)
            {
                try
                {
                    SaveManager.DeleteCurrentSlotMidGameSave();
                    LogBoth("Deleted multiplayer mid-game save on session exit.");
                }
                catch (Exception saveError)
                {
                    LogBoth("Failed to delete multiplayer mid-game save: " + saveError.Message);
                }
            }
            SteamSessionTeardown("leave-multiplayer");
            linkError = "";
            if (GameManager.HasInstance)
            {
                GameManager gm = GameManager.Instance;
                if (gm.IsPaused) gm.ForceUnpause();
                // LoadMainMenu lands on the native main menu (where the
                // multiplayer entry button lives) and sets
                // Foyer.DoMainMenu, so the reopen tick can show the
                // choose view right after.
                gm.LoadMainMenu();
            }
        }

        public static void NetworkMenuLayoutPostfix(MainMenuFoyerController __instance)
        {
            if (Instance != null) Instance.ConfigureNetworkMenuEntry(__instance);
        }

        private void ConfigureNetworkMenuEntry(MainMenuFoyerController menu)
        {
            if (menu == null || menu.XboxLiveButton == null || menu.NewGameButton == null) return;
            if (networkMainMenu != menu)
            {
                ClearNativeNetworkMenu();
                networkMainMenu = menu;
            }
            SyncUiLanguageState();
            dfButton entry = menu.XboxLiveButton;
            entry.Text = MenuText("MULTIPLAYER", "\u591a\u4eba\u8054\u673a");
            entry.IsEnabled = true;
            entry.IsVisible = networkMenuView == NetworkMenuView.Closed;
            Vector3 bottom = menu.QuitGameButton.RelativePosition;
            menu.NewGameButton.RelativePosition = new Vector3(bottom.x, bottom.y - 153f, bottom.z);
            entry.RelativePosition = new Vector3(bottom.x, bottom.y - 102f, bottom.z);
            menu.ControlsButton.RelativePosition = new Vector3(bottom.x, bottom.y - 51f, bottom.z);
            menu.ContinueGameButton.RelativePosition = new Vector3(bottom.x, bottom.y - 204f, bottom.z);
            List<dfControl> order = new List<dfControl>();
            if (menu.ContinueGameButton.IsEnabled) order.Add(menu.ContinueGameButton);
            order.Add(menu.NewGameButton);
            order.Add(entry);
            order.Add(menu.ControlsButton);
            order.Add(menu.QuitGameButton);
            SetMenuNavigation(order);
        }

        private static void SetMenuNavigation(List<dfControl> controls)
        {
            for (int i = 0; i < controls.Count; i++)
            {
                UIKeyControls keys = controls[i].GetComponent<UIKeyControls>();
                if (keys == null) keys = controls[i].gameObject.AddComponent<UIKeyControls>();
                keys.up = controls[(i + controls.Count - 1) % controls.Count];
                keys.down = controls[(i + 1) % controls.Count];
                keys.left = keys.right = null;
                keys.selectOnAction = controls[i] is dfButton;
                controls[i].TabIndex = i;
            }
        }

        public static bool NetworkMenuSelectedPrefix(MainMenuFoyerController __instance)
        {
            if (Instance == null) return true;
            if (!Foyer.DoMainMenu || GameManager.Instance.IsLoadingLevel
                || (bool)AccessTools.Field(typeof(MainMenuFoyerController), "m_faded").GetValue(__instance)
                || (bool)AccessTools.Field(typeof(MainMenuFoyerController), "m_wasFadedThisFrame").GetValue(__instance))
                return false;
            bool revealed = (bool)AccessTools.Method(typeof(MainMenuFoyerController), "IsDioramaRevealed")
                .Invoke(__instance, new object[] { true });
            if (revealed) Instance.OpenNativeNetworkMenu(__instance);
            return false;
        }

        private void OpenNativeNetworkMenu(MainMenuFoyerController menu)
        {
            ConfigureNetworkMenuEntry(menu);
            if (networkMenu == null) CreateNativeNetworkMenu(menu);
            SetNativeMenuButtonsVisible(false);
            networkMenu.IsVisible = true;
            if (!dfGUIManager.ModalStackContainsControl(networkMenu)) dfGUIManager.PushModal(networkMenu);
            panelOpen = false;
            // Probe before rendering Choose; a null lobby means "not checked", not unavailable.
            InstallSteamBridge();
            SetNetworkMenuView(NetworkMenuView.SteamBrowser);
        }

        private dfButton CreateNetworkMenuButton(string name, float y, MouseEventHandler action)
        {
            dfButton source = networkMainMenu.NewGameButton;
            dfButton button = networkMenu.AddControl<LobbyMenuButton>();
            button.name = name;
            button.Font = source.Font;
            button.Atlas = source.Atlas;
            button.TextScale = ApplyNetworkMenuTextScale(source.TextScale);
            button.TextScaleMode = source.TextScaleMode;
            button.TextColor = source.TextColor;
            button.FocusTextColor = source.FocusTextColor;
            button.HoverTextColor = source.HoverTextColor;
            button.PressedTextColor = source.PressedTextColor;
            button.DisabledTextColor = source.DisabledTextColor;
            button.Shadow = source.Shadow;
            button.ShadowColor = source.ShadowColor;
            button.ShadowOffset = source.ShadowOffset;
            button.Padding = new RectOffset(source.Padding.left, source.Padding.right,
                source.Padding.top, source.Padding.bottom);
            button.Pivot = dfPivotPoint.TopLeft;
            button.AutoSize = false;
            button.TextAlignment = TextAlignment.Left;
            button.VerticalAlignment = dfVerticalAlignment.Middle;
            button.RelativePosition = new Vector3(0f, y, 0f);
            button.Size = new Vector2(networkMenu.Width, 48f);
            button.IsInteractive = true;
            button.CanFocus = true;
            button.Click += action;
            button.GotFocus += delegate
            {
                AkSoundEngine.PostEvent("Play_UI_menu_select_01", networkMainMenu.gameObject);
            };
            return button;
        }

        // 菜单字号基准集中在这一个函数里（守卫 tests/test_foyer_lobby.ps1 检查它存在）：
        // 面板的行位与控件高度按画面等比缩放，但**字号不跟着缩**——缩小字号会把中文压成一团
        // 糊字（实机截图验证过）。新增标签/按钮一律经这里取基准，别再手写数字。
        private static float ApplyNetworkMenuTextScale(float baseScale)
        {
            return baseScale;
        }

        private dfLabel CreateNetworkMenuLabel(string name, float y, float height)
        {
            dfButton source = networkMainMenu.NewGameButton;
            dfLabel label = networkMenu.AddControl<dfLabel>();
            label.name = name;
            LabelFont.Apply(label, source.Font);
            label.TextScale = ApplyNetworkMenuTextScale(source.TextScale * 0.65f);
            label.AutoSize = false;
            label.WordWrap = true;
            label.ProcessMarkup = false;
            label.Color = source.TextColor;
            label.Shadow = source.Shadow;
            label.ShadowColor = source.ShadowColor;
            label.ShadowOffset = source.ShadowOffset;
            label.IsInteractive = false;
            label.Pivot = dfPivotPoint.TopLeft;
            label.Size = new Vector2(networkMenu.Width, height);
            label.RelativePosition = new Vector3(0f, y, 0f);
            return label;
        }

        private void CreateNativeNetworkMenu(MainMenuFoyerController menu)
        {
            networkMenu = menu.NewGameButton.GUIManager.AddControl<dfPanel>();
            networkMenu.name = "EtgmMultiplayerMenu";
            networkMenu.BackgroundSprite = "";
            networkMenu.Pivot = dfPivotPoint.TopLeft;
            networkMenu.Size = new Vector2(780f, 354f);
            networkMenu.ClipChildren = false;
            networkMenuTitle = CreateNetworkMenuLabel("EtgmMenuTitle", 0f, 45f);
            networkHostButton = CreateNetworkMenuButton("EtgmHost", 78f, delegate { BeginMenuHosting(); });
            networkJoinButton = CreateNetworkMenuButton("EtgmJoin", 129f,
                delegate { SetNetworkMenuView(NetworkMenuView.Join); });
            networkReconnectButton = CreateNetworkMenuButton("EtgmRejoin", 180f, delegate
            {
                if (availableClientJournal == null) return;
                SetNetworkMenuView(NetworkMenuView.Join);
                networkAddressInput.Text = availableClientJournal.address;
                BeginMenuJoining();
            });
            // 主机方式：Steam 房间（好友可见）与 IP 直连主机并存；Steam 不可用时按钮明确报不可用，
            // IP 那一项照旧可用（不把整个联机入口禁掉）。
            networkSteamHostButton = CreateNetworkMenuButton("EtgmSteamHost", 78f, delegate
            {
                if (networkMenuView != NetworkMenuView.Steam) return;
                if (TeamRoomOpen())
                {
                    // 房间已开：这一行就是"邀请好友"。提示走同一个覆盖层/状态行实现，
                    // 免得菜单里说"已打开面板"而游戏里什么也没显示。
                    if (SteamHasLobby) SteamInviteFromGame();
                    else
                    {
                        ScanFoyerLanAddresses();
                        if (foyerLanAddresses.Count > 1) foyerLanIndex = (foyerLanIndex + 1) % foyerLanAddresses.Count;
                    }
                    return;
                }
                steamRoomVisibility = SteamRoomVisibility.Unselected;
                browserCreatingRoom = false;
                SetNetworkMenuView(NetworkMenuView.SteamCreate);
            });
            networkSteamJoinButton = CreateNetworkMenuButton("EtgmSteamJoin", 129f, delegate
            {
                if (networkMenuView != NetworkMenuView.Steam) return;
                // 房间已经开着时，这一行是"离开房间"；没开时才是"加入房间"
                // （房间号填在加入页的地址框里——一个框，两种方案，计划 16.2 第 1 条）。
                if (TeamRoomOpen())
                {
                    LeaveTeamRoom();
                    return;
                }
                SetNetworkMenuView(NetworkMenuView.Join);
            });
            networkSteamBrowseButton = CreateNetworkMenuButton("EtgmSteamBrowse", 180f,
                delegate
                {
                    if (networkMenuView == NetworkMenuView.Steam)
                    {
                        directoryFriends = false;
                        SetNetworkMenuView(NetworkMenuView.SteamBrowser);
                    }
                    else if (networkMenuView == NetworkMenuView.SteamBrowser)
                        RequestSteamDirectory(true);
                });
            networkSteamStatus = CreateNetworkMenuLabel("EtgmSteamStatus", 180f, 62f);
            networkSteamMembers = CreateNetworkMenuLabel("EtgmSteamMembers", 180f, 92f);
            networkSteamRoomNameInput = networkMenu.AddControl<NetworkAddressTextbox>();
            networkSteamRoomNameInput.name = "EtgmSteamRoomName";
            networkSteamRoomNameInput.Font = menu.NewGameButton.Font;
            networkSteamRoomNameInput.TextScale = ApplyNetworkMenuTextScale(menu.NewGameButton.TextScale * 0.7f);
            // 输入框配色（深底 / 奶白字 / 亮黄铜光标 / 黄铜选区）集中在 LobbyInputStyle，与大厅同一套主题令牌。
            LobbyInputStyle(networkSteamRoomNameInput);
            networkSteamRoomNameInput.Pivot = dfPivotPoint.TopLeft;
            networkSteamRoomNameInput.Padding = new RectOffset(12, 12, 9, 6);
            networkSteamRoomNameInput.Size = new Vector2(networkMenu.Width, 48f);
            networkSteamRoomNameInput.MaxLength = 64;
            networkSteamRoomNameInput.SelectOnFocus = true;
            networkSteamRoomNameInput.Text = MenuText("My Room", "我的联机房间");
            networkSteamRoomNameInput.IsInteractive = true;
            networkSteamRoomNameInput.CanFocus = true;
            networkSteamRoomNameInput.BackgroundSprite = networkSteamRoomNameInput.SelectionSprite = "input-fill";
            networkSteamPublicButton = CreateNetworkMenuButton("EtgmSteamPublic", 0f,
                delegate
                {
                    if (networkMenuView == NetworkMenuView.SteamBrowser || networkMenuView == NetworkMenuView.Choose)
                    {
                        directoryFriends = false;
                        browserFilterDirty = true;
                        browserPage = 0;
                        SetNetworkMenuView(NetworkMenuView.SteamBrowser);
                        RequestSteamDirectory(true);
                    }
                    else if (networkMenuView == NetworkMenuView.Steam && SteamBoardActive())
                    {
                        // 设计 §4.2：房间开着时房主可在"公开 / 仅好友可见"之间切换。
                        if (!ChangeSteamVisibility(SteamRoomVisibility.Public))
                            SetSteamNotice(string.IsNullOrEmpty(steamError)
                                ? MenuText("Visibility cannot change right now.", "当前不可修改可见性。") : steamError, 8f);
                        else RefreshSteamRoomPage();
                    }
                    else
                    {
                        steamRoomVisibility = SteamRoomVisibility.Public;
                        SetNetworkMenuView(NetworkMenuView.SteamCreate);
                    }
                });
            networkSteamFriendsButton = CreateNetworkMenuButton("EtgmSteamFriends", 0f,
                delegate
                {
                    if (networkMenuView == NetworkMenuView.SteamBrowser || networkMenuView == NetworkMenuView.Choose)
                    {
                        directoryFriends = true;
                        browserFilterDirty = true;
                        browserPage = 0;
                        SetNetworkMenuView(NetworkMenuView.SteamBrowser);
                        RequestSteamDirectory(true);
                    }
                    else if (networkMenuView == NetworkMenuView.Steam && SteamBoardActive())
                    {
                        if (!ChangeSteamVisibility(SteamRoomVisibility.Friends))
                            SetSteamNotice(string.IsNullOrEmpty(steamError)
                                ? MenuText("Visibility cannot change right now.", "当前不可修改可见性。") : steamError, 8f);
                        else RefreshSteamRoomPage();
                    }
                    else
                    {
                        steamRoomVisibility = SteamRoomVisibility.Friends;
                        SetNetworkMenuView(NetworkMenuView.SteamCreate);
                    }
                });
            networkSteamCreateButton = CreateNetworkMenuButton("EtgmSteamCreate", 0f, delegate
            {
                if (networkMenuView == NetworkMenuView.SteamBrowser || networkMenuView == NetworkMenuView.Choose)
                {
                    steamRoomVisibility = SteamRoomVisibility.Unselected;
                    browserCreatingRoom = networkMenuView == NetworkMenuView.SteamBrowser;
                    SetNetworkMenuView(NetworkMenuView.SteamCreate);
                    return;
                }
                if (networkMenuView != NetworkMenuView.SteamCreate) return;
                // 设计 §2.2：创建进行中不重复提交，按钮变"取消创建"；取消后迟到的成功
                // 回调走 stale-lobby-created 释放它自己的房间，不会留下半成品。
                if (steamLobby != null && steamLobby.Phase == SteamLobbyPhase.CreatingLobby)
                {
                    LeaveSteamLobby("create-cancel");
                    networkSteamStatus.Text = MenuText("Create cancelled.", "已取消创建。");
                    return;
                }
                if (steamLobby != null && steamLobby.Phase != SteamLobbyPhase.Idle
                    && steamLobby.Phase != SteamLobbyPhase.Unavailable)
                {
                    networkSteamStatus.Text = MenuText("Please wait for the current Steam request.",
                        "请等待当前 Steam 请求结束。");
                    return;
                }
                if (!BeginSteamHostLobby(networkSteamRoomNameInput.Text, steamRoomVisibility))
                {
                    networkSteamStatus.Text = string.IsNullOrEmpty(steamError)
                        ? MenuText("Steam room could not be created.", "Steam 房间创建失败。") : steamError;
                }
                // Remain on the form while the asynchronous operation is pending.
                // Its Back action cancels the operation; the success callback opens the room.
            });
            networkSteamRoomRows = new dfButton[5];
            for (int row = 0; row < networkSteamRoomRows.Length; row++)
            {
                int captured = row;
                networkSteamRoomRows[row] = CreateNetworkMenuButton("EtgmSteamRoom" + row, 0f,
                    delegate
                    {
                        if (networkMenuView == NetworkMenuView.SteamBrowser) SelectBrowserRow(captured);
                    });
            }
            // 房间开着时的“复制房间号”住在四格大厅（dfGUI 按钮 networkSteamCopyButton），
            // 状态行在无房间态显示 Steam 可用性/阶段。
            // R13.4：房间页的第三行——房主按它才真正开局（先建房、先邀请，再开始）。
            networkSteamStartButton = CreateNetworkMenuButton("EtgmSteamStart", 277f, delegate
            {
                if (networkMenuView != NetworkMenuView.Steam) return;
                if (!(SteamHasLobby ? StartSteamHostFromRoom() : StartTeamCharacterSelection()))
                    SetSteamNotice(MenuText("Cannot start yet; waiting for team connections.",
                        "暂时无法开始，正在等待队伍连接完成。"), 8f);
            });
            // Choose 页多一行"Steam 联机"：IP 两项与它各自独立，Steam 不可用时这一行明说不可用，
            // 但**不会**把 IP 入口一起禁掉（计划 16.2 第 1 条）。
            networkSteamButton = CreateNetworkMenuButton("EtgmSteam", 180f,
                delegate { SetNetworkMenuView(NetworkMenuView.Steam); });
            networkContinueHostButton = CreateNetworkMenuButton("EtgmContinueHost", 180f, delegate
            {
                if (networkMenuView != NetworkMenuView.Choose) return;
                if (BeginHostContinuation()) EnterFoyerFromNetworkMenu();
                else networkMenuStatus.Text = string.IsNullOrEmpty(hostCheckpointError)
                    ? MenuText("HOST CHECKPOINT UNAVAILABLE", "\u4e3b\u673a\u68c0\u67e5\u70b9\u65e0\u6cd5\u6062\u590d")
                    : hostCheckpointError;
            });
            networkAddressLabel = CreateNetworkMenuLabel("EtgmAddressLabel", 55f, 38f);
            networkAddressInput = networkMenu.AddControl<NetworkAddressTextbox>();
            networkAddressInput.name = "EtgmHostAddress";
            networkAddressInput.Font = menu.NewGameButton.Font;
            dfAtlas inputAtlas = networkMenu.gameObject.AddComponent<dfAtlas>();
            networkInputMaterial = new Material(menu.NewGameButton.Atlas.Material);
            networkInputMaterial.mainTexture = Texture2D.whiteTexture;
            inputAtlas.Material = networkInputMaterial;
            inputAtlas.AddItem(new dfAtlas.ItemInfo {
                name = "input-fill", region = new Rect(0f, 0f, 1f, 1f), sizeInPixels = Vector2.one });
            networkAddressInput.Atlas = inputAtlas;
            networkAddressInput.TextScale = ApplyNetworkMenuTextScale(menu.NewGameButton.TextScale * 0.7f);
            LobbyInputStyle(networkAddressInput);
            networkAddressInput.Pivot = dfPivotPoint.TopLeft;
            networkAddressInput.RelativePosition = new Vector3(0f, 98f, 0f);
            networkAddressInput.Padding = new RectOffset(12, 12, 9, 6);
            networkAddressInput.Size = new Vector2(networkMenu.Width, 54f);
            networkAddressInput.MaxLength = 64;
            networkAddressInput.SelectOnFocus = true;
            networkAddressInput.Text = ipField;
            networkAddressInput.IsInteractive = true;
            networkAddressInput.CanFocus = true;
            networkAddressInput.BackgroundSprite = networkAddressInput.SelectionSprite = "input-fill";
            networkSteamRoomNameInput.Atlas = inputAtlas;
            EnsureBrowserControls();
            networkAddressInput.TextSubmitted += delegate { BeginMenuJoining(); };
            networkAddressInput.TextCancelled += delegate { BackFromNetworkMenu(); };
            networkMenuStatus = CreateNetworkMenuLabel("EtgmConnectionStatus", 164f, 80f);
            networkConnectButton = CreateNetworkMenuButton("EtgmConnect", 248f, delegate { BeginMenuJoining(); });
            networkBackButton = CreateNetworkMenuButton("EtgmBack", 299f, delegate { BackFromNetworkMenu(); });
            // 四格大厅的格子控件（素材条带 + 盖字底 + 名字标签）懒建一次，房间页专用。
            EnsureSteamBoardControls();
            networkMenu.IsVisible = false;
        }

        // ---- 加入输入框的剪贴板快捷键（Ctrl+A/C/X/V）--------------------------
        // 三条入口共用一个执行体：OnKeyDown 组合键（夹具合成按键）、OnKeyPress 控制字符
        // （真实游戏唯一通路）、TickNativeNetworkMenu 的轮询兜底（个别环境 inputString
        // 不带控制字符）。同一帧可能两条入口触发同一个键，按“帧+键”去重（不同键同帧
        // 都放行——夹具就靠连续合成 Ctrl+A 再 Ctrl+V）。
        private int addressClipboardFrame = -1;
        private char addressClipboardKind;

        internal bool AddressClipboardShortcut(NetworkAddressTextbox box, char kind)
        {
            if (kind != '\x16' && kind != '\x01' && kind != '\x03' && kind != '\x18') return false;
            if (Time.frameCount == addressClipboardFrame && kind == addressClipboardKind) return true;
            if (box == null || box.ReadOnly) return false;
            switch (kind)
            {
                case '\x16': // Ctrl+V：Win32 直读 + 清洗（换行/控制字符会顶乱输入框）
                    {
                        string paste = ClipboardText.Clean(ClipboardBridge.GetText());
                        if (string.IsNullOrEmpty(paste)) return false;
                        box.PasteAtCursor(paste);
                        break;
                    }
                case '\x01': // Ctrl+A 全选
                    box.SelectAll();
                    break;
                case '\x03': // Ctrl+C：有选择复制选择，没选择复制全文
                    {
                        string selected = box.SelectionLength > 0 ? box.SelectedTextWithSurrogatePairs() : null;
                        string copy = string.IsNullOrEmpty(selected) ? box.Text : selected;
                        if (string.IsNullOrEmpty(copy)) return false;
                        if (!ClipboardBridge.SetText(copy)) return false;
                        break;
                    }
                case '\x18': // Ctrl+X：剪切选择；没有选择时不吞键
                    {
                        if (box.SelectionLength <= 0) return false;
                        if (!ClipboardBridge.SetText(box.SelectedTextWithSurrogatePairs())) return false;
                        box.PasteAtCursor("");
                        break;
                    }
                default:
                    return false;
            }
            addressClipboardFrame = Time.frameCount;
            addressClipboardKind = kind;
            return true;
        }

        // 轮询兜底：只在加入页且地址框持有焦点时生效。
        private void TickAddressClipboardShortcuts()
        {
            if (networkMenuView == NetworkMenuView.Closed) return;
            NetworkAddressTextbox box = dfGUIManager.ActiveControl as NetworkAddressTextbox;
            if (box == null || !box.IsVisible || !box.IsEnabled || box.ReadOnly
                || networkMenu == null || !box.transform.IsChildOf(networkMenu.transform)) return;
            if (!Input.GetKey(KeyCode.LeftControl) && !Input.GetKey(KeyCode.RightControl)) return;
            if (Input.GetKeyDown(KeyCode.V)) AddressClipboardShortcut(box, '\x16');
            else if (Input.GetKeyDown(KeyCode.A)) AddressClipboardShortcut(box, '\x01');
            else if (Input.GetKeyDown(KeyCode.C)) AddressClipboardShortcut(box, '\x03');
            else if (Input.GetKeyDown(KeyCode.X)) AddressClipboardShortcut(box, '\x18');
        }

        private void LayoutNativeNetworkMenu()
        {
            SyncUiLanguageState();
            LayoutMenuPresentation();
        }

        private void SetNetworkMenuView(NetworkMenuView view)
        {
            if (networkMenuView == NetworkMenuView.SteamBrowser && view != NetworkMenuView.SteamBrowser)
                CancelSteamDirectory();
            networkMenuView = view;
            bool choose = view == NetworkMenuView.Choose;
            bool steam = view == NetworkMenuView.Steam;
            bool steamCreate = view == NetworkMenuView.SteamCreate;
            bool steamBrowser = view == NetworkMenuView.SteamBrowser;
            if ((steamBrowser || choose) && networkSteamCreateButton != null)
                networkSteamCreateButton.IsEnabled = true;
            SetBrowserControlsVisible(steamBrowser);
            bool connecting = view == NetworkMenuView.Connecting;
            // 加入页/连接页共用地址框那套控件；Steam 页是独立的房间页，两者不许同屏。
            bool addressView = view == NetworkMenuView.Join || connecting;
            bool roomOpen = TeamRoomOpen();
            networkMenuTitle.Text = steamCreate
                ? MenuText("CREATE ROOM", "创建联机房间")
                : steamBrowser
                    ? MenuText("MULTIPLAYER LOBBY", "联机大厅")
                    : view == NetworkMenuView.Join || connecting
                        ? MenuText("JOIN BY ROOM ID / IP", "房间号 / IP 加入")
                        : steam
                            ? (roomOpen ? MenuText("TEAM ROOM", "集结队伍") : MenuText("MULTIPLAYER", "联机大厅"))
                            : MenuText("MULTIPLAYER", "联机大厅");
            networkHostButton.Text = MenuText("HOST GAME", "\u4f5c\u4e3a\u4e3b\u673a");
            networkJoinButton.Text = MenuText("JOIN GAME", "\u52a0\u5165\u6e38\u620f");
            networkReconnectButton.Text = MenuText("REJOIN LAST RUN (SLOT ", "重新加入上一局（槽 ")
                + SaveManager.CurrentSaveSlot + MenuText(")", "）");
            networkContinueHostButton.Text = MenuText("CONTINUE LAST RUN (SLOT ", "继续上一局（槽 ")
                + SaveManager.CurrentSaveSlot + MenuText(")", "）");
            // 标签别再写 Ctrl+V 提示（太长会被 logo 压住，用户截图），提示移到下方状态行。
            networkAddressLabel.Text = MenuText("STEAM LOBBY ID OR LAN IP[:PORT]", "输入 Steam 房间号或局域网 IP[:端口]");
            networkSteamHostButton.Text = roomOpen
                ? MenuText("INVITE FRIENDS (STEAM)", "邀请好友（Steam）")
                : MenuText("CREATE STEAM LOBBY", "Steam 创建房间");
            // 房间开着时第二行是"离开房间"：房间页必须能自己退房，而不是只能靠返回键留下
            // 一个别人还能进的空房间（旧版只有创建和加入两个语义，退房只能靠关菜单）。
            networkSteamJoinButton.Text = roomOpen
                ? MenuText("LEAVE STEAM ROOM", "离开 Steam 房间")
                : MenuText("JOIN STEAM ROOM", "加入 Steam 房间");
            networkSteamBrowseButton.Text = steamBrowser
                ? MenuText("REFRESH ROOMS", "刷新房间")
                : MenuText("BROWSE PUBLIC ROOMS", "浏览公开房间");
            networkSteamPublicButton.Text = steamRoomVisibility == SteamRoomVisibility.Public
                ? MenuText("[x] PUBLIC", "[√] 公开") : MenuText("[ ] PUBLIC", "[ ] 公开");
            networkSteamFriendsButton.Text = steamRoomVisibility == SteamRoomVisibility.Friends
                ? MenuText("[x] FRIENDS ONLY", "[√] 仅好友可见") : MenuText("[ ] FRIENDS ONLY", "[ ] 仅好友可见");
            networkSteamCreateButton.Text = MenuText("CREATE ROOM", "创建房间");
            // 房主在房间里、且还没开局时才出现"开始游戏"；它是房主真正进入前厅的唯一入口
            // （好友可以先在名单里等，房主准备好再开始）。客户端同位置是禁用的"等待主机"。
            bool board = steam && roomOpen; // 房间开着：整页换成固定四格大厅
            networkSteamStartButton.Text = MenuText("ENTER ASSEMBLY FOYER", "进入集结前厅");
            networkSteamStartButton.IsVisible = board;
            RefreshSteamEntryButton();
            networkConnectButton.Text = MenuText("CONNECT", "\u8fde\u63a5");
            networkBackButton.Text = connecting ? MenuText("CANCEL", "\u53d6\u6d88") : MenuText("BACK", "\u8fd4\u56de");
            networkMenuStatus.Text = choose && availableClientJournal == null && !string.IsNullOrEmpty(recoveryError)
                ? recoveryError : "";
            networkHostButton.IsVisible = networkJoinButton.IsVisible = choose;
            // Steam 页两行在两种形态下都出现：无房间=创建/加入（全宽），有房间=邀请/离开
            //（四格大厅的右列半宽按钮）。文案在上方按 roomOpen 切换。
            networkSteamHostButton.IsVisible = networkSteamJoinButton.IsVisible = steam;
            networkSteamBrowseButton.IsVisible = steam || steamBrowser;
            networkSteamCreateButton.IsVisible = steamCreate || steamBrowser || choose;
            networkSteamPublicButton.IsVisible = steamCreate || steamBrowser || (board && SteamHasLobby);
            networkSteamFriendsButton.IsVisible = steamCreate || steamBrowser || (board && SteamHasLobby);
            networkSteamRoomNameInput.IsVisible = steamCreate;
            if (steamCreate && string.IsNullOrEmpty(networkSteamRoomNameInput.Text))
                networkSteamRoomNameInput.Text = MenuText("My Room", "我的联机房间");
            if (networkSteamRoomRows != null)
                for (int i = 0; i < networkSteamRoomRows.Length; i++)
                    networkSteamRoomRows[i].IsVisible = steamBrowser;
            networkSteamButton.IsVisible = choose;
            if (networkSteamCopyButton != null) networkSteamCopyButton.IsVisible = board;
            if (!board) HideSteamBoardControls();
            // 状态行：房间页（无论开没开房）与加入页都显示；房间开着时显示"房间号 + 人数"。
            networkSteamStatus.IsVisible = steam || steamCreate || steamBrowser || view == NetworkMenuView.Join;
            if (networkSteamStatus.IsVisible)
                networkSteamStatus.Text = board ? BoardSubtitle()
                    : steamBrowser ? (directoryBusy ? MenuText("SEARCHING ROOMS...", "正在查询房间…")
                        : string.IsNullOrEmpty(directoryError) ? MenuText("SELECT A ROOM TO JOIN.", "选择一个房间加入。")
                        : directoryError)
                    : steamCreate ? MenuText("Choose visibility before creating.", "创建前请选择房间可见性。")
                    : SteamStatusText();
            // 连接/恢复状态行属于选择页与加入页；Steam 房间页有自己的一行，两者同屏就会叠字
            // （夹具的 `MenuControlsDoNotOverlap` 就是这么量出来的）。
            networkMenuStatus.IsVisible = !steam && !steamCreate && !steamBrowser;
            if (view == NetworkMenuView.Join)
                networkMenuStatus.Text = "";
            networkSteamMembers.IsVisible = false;
            networkSteamMembers.Text = "";
            networkReconnectButton.IsVisible = choose && availableClientJournal != null;
            networkContinueHostButton.IsVisible = choose && availableHostCheckpoint != null;
            // Choose 页的行序：主机(78) → 加入(129) → Steam 联机(180) → 重新加入(231) → 继续上一局(282)，
            // 之后是状态行与返回。行数会变（Steam 这一行始终在，两个恢复按钮按可用性出现），
            // 所以位置从"最后一行"算出来、面板高度跟着走——不再维护两套写死的数字。
            // 用户要求（2026-09-24）：行位与控件高度都按游戏画面等比缩放（设计值 × s）。
            Vector2 layoutScreen = networkMainMenu.NewGameButton.GUIManager.GetScreenSize();
            float s = PanelLayoutScale(layoutScreen);
            float lastRow = 180f;
            if (networkReconnectButton.IsVisible) lastRow = 231f;
            if (networkContinueHostButton.IsVisible) lastRow = networkReconnectButton.IsVisible ? 282f : 231f;
            float statusRow = (lastRow + 51f) * s;
            float chooseBackRow = statusRow + 68f * s;
            networkReconnectButton.RelativePosition = new Vector3(0f, 231f * s, 0f);
            networkContinueHostButton.RelativePosition =
                new Vector3(0f, (networkReconnectButton.IsVisible ? 282f : 231f) * s, 0f);
            // 诊断/主机检查点两行（CHOOSE 页）与所有按钮的基础高度（各页自己的布局会覆盖特殊排布的行）。
            networkHostButton.RelativePosition = new Vector3(0f, 78f * s, 0f);
            networkJoinButton.RelativePosition = new Vector3(0f, 129f * s, 0f);
            networkSteamButton.RelativePosition = new Vector3(0f, 180f * s, 0f);
            networkHostButton.Height = networkJoinButton.Height = 40f * s;
            networkReconnectButton.Height = networkContinueHostButton.Height = 40f * s;
            networkSteamButton.Height = 40f * s;
            networkAddressLabel.Height = 38f * s;
            networkAddressInput.Height = 54f * s;
            networkConnectButton.Height = 40f * s;
            networkSteamRoomNameInput.Height = 48f * s;
            // Steam 页（没有房间时）：状态(47) → 创建(226) → 加入(277) → 返回(328)。
            // 房间开着时这一页整体换成 dfGUI 四格大厅（LayoutSteamBoard 每帧重排行位），
            // 这些 y 只对无房间态有意义。
            // 旧版把名单/复制/邀请/开始全塞进 dfGUI 行，状态行换行溢出压名单
            // （用户截图里“名字显示不全”其实是叠字+底部截断），这就是大厅替换的直接原因。
            // 加入页：地址标签(55) → 地址框(98) → Steam 进度(158) → 连接进度(204) →
            // 连接(288) → 返回(339)。两套行位置各自成一套，**绝不复用同一批 y**。
            const float steamStatusRow = 47f, steamRow1 = 226f,
                steamRow2 = 277f, steamBackRow = 328f;
            const float joinSteamRow = 158f, joinStatusRow = 204f, joinConnectRow = 288f, joinBackRow = 339f;
            float backRow = steamCreate ? 345f * s : steamBrowser ? 471f * s
                : steam ? steamBackRow * s : choose ? chooseBackRow : joinBackRow * s;
            networkBackButton.RelativePosition = new Vector3(0f, backRow, 0f);
            networkMenu.Height = steamBrowser ? 508f * s : backRow + 66f * s;
            networkSteamStatus.RelativePosition = new Vector3(0f,
                (steamCreate || steamBrowser ? 47f : steam ? steamStatusRow : joinSteamRow) * s, 0f);
            networkSteamStatus.Height = (steam || steamCreate || steamBrowser ? 48f : 40f) * s;
            networkSteamHostButton.RelativePosition = new Vector3(0f, steamRow1 * s, 0f);
            networkSteamJoinButton.RelativePosition = new Vector3(0f, steamRow2 * s, 0f);
            networkSteamHostButton.Height = networkSteamJoinButton.Height = 40f * s;
            networkSteamBrowseButton.Height = 40f * s;
            networkSteamCreateButton.Height = 40f * s;
            networkSteamPublicButton.Height = networkSteamFriendsButton.Height = 40f * s;
            networkAddressLabel.RelativePosition = new Vector3(0f, 55f * s, 0f);
            networkAddressInput.RelativePosition = new Vector3(0f, 98f * s, 0f);
            if (steamCreate)
            {
                networkSteamRoomNameInput.RelativePosition = new Vector3(0f, 100f * s, 0f);
                networkSteamPublicButton.RelativePosition = new Vector3(0f, 157f * s, 0f);
                networkSteamFriendsButton.RelativePosition = new Vector3(0f, 208f * s, 0f);
                networkSteamCreateButton.RelativePosition = new Vector3(0f, 277f * s, 0f);
            }
            if (steamBrowser)
            {
                networkSteamPublicButton.RelativePosition = new Vector3(0f, 93f * s, 0f);
                networkSteamFriendsButton.RelativePosition = new Vector3(0f, 93f * s, 0f);
                networkSteamPublicButton.Size = networkSteamFriendsButton.Size =
                    new Vector2((networkMenu.Width - 8f * s) * 0.5f, 42f * s);
                networkSteamFriendsButton.RelativePosition = new Vector3(
                    (networkMenu.Width - 8f * s) * 0.5f + 8f * s, 93f * s, 0f);
                for (int i = 0; i < networkSteamRoomRows.Length; i++)
                {
                    networkSteamRoomRows[i].RelativePosition = new Vector3(0f, (142f + i * 38f) * s, 0f);
                    networkSteamRoomRows[i].Size = new Vector2(networkMenu.Width, 34f * s);
                }
                networkSteamCreateButton.RelativePosition = new Vector3(0f, 342f * s, 0f);
            }
            if (networkContinueHostButton.IsVisible)
                networkMenuStatus.Text = MenuText("Slot ", "存档槽 ") + SaveManager.CurrentSaveSlot + " · "
                    + MenuText("FLOOR CHECKPOINT ", "\u5173\u5361\u8d77\u70b9\u68c0\u67e5\u70b9 ")
                    + availableHostCheckpoint.floor.generation;
            else if (choose && !networkReconnectButton.IsVisible && !string.IsNullOrEmpty(hostCheckpointError))
                networkMenuStatus.Text = hostCheckpointError;
            else if (choose && networkReconnectButton.IsVisible)
                networkMenuStatus.Text = MenuText("Slot ", "存档槽 ") + SaveManager.CurrentSaveSlot
                    + MenuText(" · Rejoin your last run.", " · 重新加入本人上一局。");
            else if (choose && !networkReconnectButton.IsVisible && string.IsNullOrEmpty(networkMenuStatus.Text))
                networkMenuStatus.Text = MenuText("Save slot ", "当前存档槽 ") + SaveManager.CurrentSaveSlot
                    + MenuText(" has no multiplayer checkpoint; saves from other slots are kept separate.",
                        " 没有可继续的联机记录；其他槽的记录不会代入。");
            networkMenuStatus.RelativePosition = new Vector3(0f, (choose ? statusRow : joinStatusRow * s), 0f);
            networkMenuStatus.Height = (choose ? 62f : 76f) * s;
            // 地址标签/地址框/连接键**只属于**加入页与连接页。Steam 房间页把它们全部隐藏——
            // 不是"留在原地不管"，那正是用户截图里"地址框压在房间按钮上"的来源。
            networkAddressLabel.IsVisible = networkAddressInput.IsVisible = addressView;
            networkConnectButton.IsVisible = addressView;
            networkConnectButton.RelativePosition = new Vector3(0f, joinConnectRow * s, 0f);
            networkConnectButton.IsEnabled = !connecting;
            networkAddressInput.ReadOnly = connecting;
            networkAddressInput.IsInteractive = !connecting;
            steamRoomPageOpen = roomOpen;
            // 房间开着时整页是 dfGUI 四格大厅，键盘导航与鼠标点击都走游戏自己的 UI 栈；
            // 其余页面照旧走 dfGUI 焦点链。
            List<dfControl> controls = choose
                ? new List<dfControl> { networkHostButton, networkJoinButton, networkBackButton }
                : board
                    ? new List<dfControl> { networkSteamPublicButton, networkSteamFriendsButton,
                        networkSteamCopyButton, networkSteamHostButton,
                        networkSteamStartButton, networkSteamJoinButton,
                        networkSteamBrowseButton, networkBackButton }
                : steamCreate
                    ? new List<dfControl> { networkSteamRoomNameInput, networkSteamPublicButton,
                        networkSteamFriendsButton, networkSteamCreateButton, networkBackButton }
                : steamBrowser
                    ? new List<dfControl> { networkSteamPublicButton, networkSteamFriendsButton,
                        browserSearch, browserJoinable, browserCompatible, browserDistance,
                        networkSteamRoomRows[0], networkSteamRoomRows[1], networkSteamRoomRows[2],
                        networkSteamRoomRows[3], networkSteamRoomRows[4], browserPrevious, browserNext,
                        networkSteamBrowseButton, browserJoin, networkSteamCreateButton, networkBackButton }
                : steam
                    ? new List<dfControl> { networkSteamHostButton, networkSteamJoinButton,
                        networkSteamBrowseButton, networkBackButton }
                : connecting ? new List<dfControl> { networkBackButton }
                : new List<dfControl> { networkAddressInput, networkConnectButton, networkBackButton };
            if (choose && networkReconnectButton.IsVisible) controls.Insert(2, networkReconnectButton);
            if (choose && networkContinueHostButton.IsVisible) controls.Insert(2, networkContinueHostButton);
            LayoutNativeNetworkMenu();
            TickSteamBoardPage();
            LayoutSteamBoard();
            LayoutBrowser();
            if (board)
            {
                if (networkMidRunJoinButton != null && networkMidRunJoinButton.IsVisible)
                    controls.Insert(2, networkMidRunJoinButton);
                if (networkFriendlyGoopButton != null && networkFriendlyGoopButton.IsVisible)
                {
                    int startIndex = controls.IndexOf(networkSteamStartButton);
                    if (startIndex >= 0) controls.Insert(startIndex, networkFriendlyGoopButton);
                    else controls.Add(networkFriendlyGoopButton);
                }
                if (networkLanCopyButton != null && networkLanCopyButton.IsVisible)
                    controls.Insert(controls.IndexOf(networkSteamCopyButton) + 1, networkLanCopyButton);
                if (networkLanSwitchButton != null && networkLanSwitchButton.IsVisible)
                    controls.Add(networkLanSwitchButton);
            }
            else if ((steamCreate || choose) && networkMidRunJoinButton != null && networkMidRunJoinButton.IsVisible)
            {
                controls.Insert(Mathf.Min(3, controls.Count), networkMidRunJoinButton);
            }
            if (choose || steamBrowser)
            {
                controls.Remove(networkSteamPublicButton);
                controls.Remove(networkSteamFriendsButton);
                controls.Insert(0, menuIpTab);
                controls.Insert(0, networkSteamFriendsButton);
                controls.Insert(0, networkSteamPublicButton);
                if (steamBrowser) controls.Add(menuRoomIdButton);
            }
            networkLobbyNavigation.Reset(controls);
            networkLobbyNavigation.Refresh(networkMenu);
            if (controls.Count > 0)
            {
                if (choose) networkHostButton.Focus();
                else
                    foreach (dfControl control in controls)
                        if (control != null && control.IsVisible && control.IsEnabled
                            && control.CanFocus && control.IsInteractive) { control.Focus(); break; }
            }
            if (steamBrowser)
            {
                directoryVisible = true;
                RequestSteamDirectory(false);
            }
            else directoryVisible = false;
            // 面板是 GUIManager 的顶层控件：把整棵树对齐到主菜单按钮所在的层（相机只渲染该层），
            // 否则 AddControl 出来的 GameObject 留在 layer 0，相机看不见它们。
            if (networkMenu.IsVisible) MatchMenuLayer(networkMenu);
        }

        // 主菜单 UI 相机只渲染自己那一层（实测 cullingMask 只含该层），而 AddControl 出来的
        // GameObject 默认落在 layer 0 ⇒ 相机看不到它们。对齐后 dfGUI 侧数据（渲染列表、几何、层、z）
        // 与原生控件完全一致。注意：主菜单路径下面板仍不进画面的根因尚未确定（非本轮改动引入），
        // 证据与已排除项见台账 F.239 与 docs/lobby-v1/公开房间大厅设计.md 同日期小节。
        private void MatchMenuLayer(dfControl control)
        {
            if (control == null || networkMainMenu == null || networkMainMenu.NewGameButton == null) return;
            int layer = networkMainMenu.NewGameButton.gameObject.layer;
            SetLayerRecursive(control, layer);
        }

        private static void SetLayerRecursive(dfControl control, int layer)
        {
            if (control == null) return;
            if (control.gameObject.layer != layer) control.gameObject.layer = layer;
            foreach (dfControl child in control.Controls) SetLayerRecursive(child, layer);
        }

        private void TickSteamBrowserPage()
        {
            if (networkMenuView != NetworkMenuView.SteamBrowser || networkSteamRoomRows == null) return;
            TickSteamDirectory();
            UpdateBrowser();
        }

        // 创建页每帧刷新（设计 §2.2）：创建进行中按钮禁用重复提交、显示"创建中"并可取消，
        // 完成后按钮回到常规文案；失败保留用户已填内容与可读原因。
        private void TickSteamCreatePage()
        {
            if (networkMenuView != NetworkMenuView.SteamCreate || networkSteamCreateButton == null) return;
            bool creating = steamLobby != null && steamLobby.Phase == SteamLobbyPhase.CreatingLobby;
            networkSteamCreateButton.IsEnabled = !creating
                && steamRoomVisibility != SteamRoomVisibility.Unselected
                && SteamRoomText.Clean(networkSteamRoomNameInput.Text, 64).Length > 0;
            networkSteamCreateButton.Text = creating
                ? MenuText("CREATING", "创建中...")
                : MenuText("CREATE ROOM", "创建房间");
            if (creating)
                networkSteamStatus.Text = MenuText("CREATING ROOM...", "正在创建房间…");
            else if (steamLobby != null && !steamLobby.SteamEntryAvailable) networkSteamStatus.Text = SteamAvailabilityDetail();
            else if (!string.IsNullOrEmpty(steamError)) networkSteamStatus.Text = steamError;
            if (steamLobby != null && steamLobby.CurrentLobbyId.Length > 0
                && steamLobby.Phase == SteamLobbyPhase.LobbyReady)
                SetNetworkMenuView(NetworkMenuView.Steam);
        }

        // 房间页每一帧的轻量刷新：房间开/关会改变整页形态（创建/加入行 ↔ 四格大厅）。
        // 名单、复制反馈、开始按钮都住在 TickSteamBoardPage / LayoutSteamBoard，这里不再管。
        private void RefreshSteamRoomPage()
        {
            if (networkSteamMembers == null) return;
            bool open = TeamRoomOpen();
            if (open != steamRoomPageOpen && networkMenuView == NetworkMenuView.Steam)
            {
                SetNetworkMenuView(NetworkMenuView.Steam);
            }
        }

        private bool BeginClientConnection(string address)
        {
            if (listenFailed)
            {
                linkError = MenuText("UDP port unavailable.", "UDP \u7aef\u53e3\u4e0d\u53ef\u7528\u3002");
                return false;
            }
            IPEndPoint target;
            if (!ParseConnectTarget(address, cfgRemotePort.Value, out target))
            {
                linkError = MenuText("Enter an IPv4 address or IPv4:port; IPv6 is not supported.", "\u8bf7\u8f93\u5165 IPv4 \u5730\u5740\u6216 IPv4:\u7aef\u53e3\uff1b\u4e0d\u652f\u6301 IPv6\u3002");
                return false;
            }
            // R13.3：IP 入口开局 = 这一局用 UDP transport（句柄由 UDP adapter 分配），
            // 与 Steam 房间开局**互斥**：不允许中途换 transport。
            if (!UseUdpTransport())
            {
                linkError = udpTransport == null
                    ? MenuText("UDP port unavailable.", "UDP 端口不可用。")
                    : MenuText("Leave the current session before using LAN/IP.", "请先离开当前会话，再使用局域网/IP 连接。");
                return false;
            }
            PeerHandle handle = udpTransport == null ? default(PeerHandle) : udpTransport.HandleFor(target);
            if (!handle.IsValid)
            {
                linkError = MenuText("UDP port unavailable.", "UDP \u7aef\u53e3\u4e0d\u53ef\u7528\u3002");
                return false;
            }
            if (ReconnectCurrentClient(handle)) return true;
            if (hosting || (HasManualPeer && !manualPeer.Equals(handle)))
                LeaveNetworkSession("replace-session", true);
            else
            {
                ClearPeerState();
                ClearEnemies();
            }
            PrepareClientRecovery(handle);
            hosting = false;
            sessionStarted = false;
            clientTeamEntryGranted = false;
            SetManualPeer(handle);
            link = LinkState.Connecting;
            linkError = "";
            sinceLastRx = 999f;
            helloTimer = 0f;
            ipField = address.Trim();
            LogBoth("Connecting to " + ConnectionText(handle) + " over udp ...");
            return true;
        }

        private void BeginMenuJoining()
        {
            if (networkMenuView != NetworkMenuView.Join) return;
            connectionFromBrowser = false;
            string target = networkAddressInput.Text == null ? "" : networkAddressInput.Text.Trim();
            // R13（计划 16.2 第 1 条）：同一个地址框既收主机地址，也收 Steam 房间号。
            // 判据是纯函数 `SteamJoinTargets.Classify`（离线合同套件里逐条测过）。
            SteamJoinTarget targetKind = SteamJoinTargets.Classify(target);
            if (targetKind == SteamJoinTarget.SteamPeerAddress)
            {
                string resolvedLobby = null;
                ulong hostSteamId;
                if (SteamJoinTargets.TryExtractSteamPeerId(target, out hostSteamId))
                    TryResolveSteamPeerLobbyId(hostSteamId, out resolvedLobby);
                if (string.IsNullOrEmpty(resolvedLobby))
                {
                    networkMenuStatus.Text = MenuText(
                        "Saved run was hosted on Steam. Join via Steam invite, Friends list, or paste the Steam Lobby ID.",
                        "该恢复存档来自 Steam 房间，请通过 Steam 邀请、好友列表或粘贴 Steam 房间号重连。");
                    return;
                }
                target = resolvedLobby;
                targetKind = SteamJoinTarget.SteamLobbyId;
            }
            if (targetKind == SteamJoinTarget.SteamLobbyId)
            {
                if (!BeginSteamJoinLobby(target))
                {
                    // The separate Steam status on the join page already shows the repair instructions.
                    networkMenuStatus.Text = steamAvailabilityReason == SteamGameBridge.InstallFailure ? ""
                        : string.IsNullOrEmpty(steamError) ? MenuText("STEAM JOIN UNAVAILABLE", "Steam 加入不可用") : steamError;
                    return;
                }
                steamJoining = true;
                steamJoinLobbyTarget = target;
                networkConnectStarted = Time.unscaledTime;
                networkConnectedAt = -1f;
                SetNetworkMenuView(NetworkMenuView.Connecting);
                return;
            }
            if (!BeginClientConnection(target))
            {
                networkMenuStatus.Text = linkError;
                return;
            }
            steamJoining = false;
            networkConnectStarted = Time.unscaledTime;
            networkConnectedAt = -1f;
            SetNetworkMenuView(NetworkMenuView.Connecting);
        }

        private void BeginMenuHosting()
        {
            if (networkMenuView != NetworkMenuView.Choose) return;
            BeginUnifiedHostSession("native-menu-unified");
        }

        private void BeginUnifiedHostSession(string source)
        {
            if (steamLobby == null) InstallSteamBridge();
            if (steamLobby != null && steamLobby.SteamEntryAvailable
                && steamLobby.Phase == SteamLobbyPhase.Idle
                && !string.IsNullOrEmpty(OwnSteamId())
                && LocalContentFingerprint() != 0)
            {
                SteamRoomVisibility visibility = steamRoomVisibility == SteamRoomVisibility.Unselected
                    ? SteamRoomVisibility.Friends : steamRoomVisibility;
                string roomName = networkSteamRoomNameInput != null
                    && SteamRoomText.Clean(networkSteamRoomNameInput.Text, 64).Length > 0
                    ? networkSteamRoomNameInput.Text : MenuText("My Room", "我的联机房间");
                if (BeginSteamHostLobby(roomName, visibility))
                {
                    if (networkMenuStatus != null)
                        networkMenuStatus.Text = MenuText("Opening Steam + LAN room...", "正在创建 Steam + 局域网房间...");
                    return;
                }
            }
            StartHostSession(source + "-lan-fallback");
        }

        // IP 主机入口显式选定 UDP；Steam 房间由独立入口启动，source 只进日志。
        private void StartHostSession(string source)
        {
            if (listenFailed)
            {
                networkMenuStatus.Text = MenuText("UDP port unavailable.", "UDP 端口不可用。");
                return;
            }
            if (!UseUdpTransport())
            {
                linkError = udpTransport == null
                    ? MenuText("UDP port unavailable.", "UDP 端口不可用。")
                    : MenuText("Leave the current session before using LAN/IP.", "请先离开当前会话，再使用局域网/IP 连接。");
                networkMenuStatus.Text = linkError;
                return;
            }
            ClearPeerState();
            ClearEnemies();
            ClearManualPeer();
            sessionStarted = false;
            hosting = true;
            link = LinkState.Listening;
            linkError = "";
            LogBoth("Host session OPENED (" + source + ") on " + TransportName(activeTransportKind)
                + " port " + boundPort + ".");
            ShowTeamRoom();
        }

        private void EnterFoyerFromNetworkMenu()
        {
            // 主菜单控制器是进入前厅的入口；从网络菜单进来时它已经被记录，但从好友邀请
            // 直接进房的那条路没有经过菜单，所以这里兜一次（拿不到就明确报错，不静默失败）。
            MainMenuFoyerController menu = networkMainMenu;
            if (menu == null) menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            if (menu == null)
            {
                LogBoth("Cannot enter the foyer: the main menu controller was not found.");
                return;
            }
            networkMainMenu = menu;
            GameManager.Instance.CurrentGameType = GameManager.GameType.SINGLE_PLAYER;
            GameManager.Instance.InjectedFlowPath = null;
            AccessTools.Method(typeof(MainMenuFoyerController), "NewGameInternal").Invoke(menu, null);
        }

        private void BackFromNetworkMenu()
        {
            if (networkMenuView == NetworkMenuView.Closed || networkMenuBackFrame == Time.frameCount) return;
            networkMenuBackFrame = Time.frameCount;
            if (networkMenuView == NetworkMenuView.Steam && TeamRoomOpen())
            {
                LeaveTeamRoom();
                return;
            }
            if (networkMenuView == NetworkMenuView.Connecting)
            {
                if (HasManualPeer)
                {
                    byte[] leave = BuildPacket(MsgLeaveSession, 0, Vector3.zero);
                    for (int attempt = 0; attempt < NativeLeaveSendCount; attempt++) SendTo(leave, manualPeer);
                }
                ResetLocalSessionState();
                linkError = "";
                // 取消一次 Steam 加入要把 lobby 一起退掉（幂等：没进过也安全）。
                if (steamJoining || (steamLobby != null && steamLobby.CurrentLobbyId.Length > 0))
                    LeaveSteamLobby("menu-cancel");
                steamJoining = false;
                steamJoinLobbyTarget = "";
                SetNetworkMenuView(connectionFromBrowser ? NetworkMenuView.SteamBrowser : NetworkMenuView.Join);
                connectionFromBrowser = false;
            }
            else if (networkMenuView == NetworkMenuView.Join) SetNetworkMenuView(NetworkMenuView.Choose);
            else if (networkMenuView == NetworkMenuView.SteamCreate)
            {
                if (steamLobby != null && steamLobby.Phase == SteamLobbyPhase.CreatingLobby)
                    LeaveSteamLobby("create-cancel");
                SetNetworkMenuView(browserCreatingRoom ? NetworkMenuView.SteamBrowser : NetworkMenuView.Steam);
            }
            else if (networkMenuView == NetworkMenuView.SteamBrowser)
                CloseNativeNetworkMenu(true);
            // Steam 页的"返回"必须真的回上一级（多人联机的入口选择页）。旧写法是 Steam → Steam，
            // 等于返回键/手柄 Cancel 在这一页原地不动：玩家进了 Steam 页就退不出菜单（实机夹具量出来的）。
            else if (networkMenuView == NetworkMenuView.Steam)
                SetNetworkMenuView(NetworkMenuView.Choose);
            else CloseNativeNetworkMenu(true);
        }

        private void SetNativeMenuButtonsVisible(bool visible)
        {
            if (networkMainMenu == null) return;
            foreach (dfButton button in new dfButton[] { networkMainMenu.NewGameButton,
                networkMainMenu.ControlsButton, networkMainMenu.XboxLiveButton, networkMainMenu.QuitGameButton,
                networkMainMenu.ContinueGameButton })
            {
                // Native visibility changes otherwise schedule New Game focus on the next frame.
                bool autoFocus = button.AutoFocus;
                button.AutoFocus = false;
                button.IsVisible = visible && button.IsEnabled;
                button.AutoFocus = autoFocus;
            }
        }

        private void CloseNativeNetworkMenu(bool restore)
        {
            CancelSteamDirectory();
            if (networkMenu != null)
            {
                if (dfGUIManager.ModalStackContainsControl(networkMenu)) dfGUIManager.PopModalToControl(networkMenu, true);
                networkMenu.IsVisible = false;
            }
            networkMenuView = NetworkMenuView.Closed;
            if (restore && networkMainMenu != null)
            {
                SetNativeMenuButtonsVisible(true);
                ConfigureNetworkMenuEntry(networkMainMenu);
                networkMainMenu.XboxLiveButton.Focus();
            }
        }

        public static void NetworkMenuDisabledPrefix(MainMenuFoyerController __instance)
        {
            if (Instance != null && Instance.networkMainMenu == __instance) Instance.CloseNativeNetworkMenu(false);
        }

        public static bool NetworkMenuUpdatePrefix(MainMenuFoyerController __instance)
        {
            EtgMultiplayerPlugin mod = Instance;
            if (mod == null || mod.networkMainMenu != __instance || mod.networkMenuView == NetworkMenuView.Closed)
                return true;
            mod.TickNativeNetworkMenu();
            return mod.networkMenuView == NetworkMenuView.Closed;
        }

        private void TickNativeNetworkMenu()
        {
            SyncUiLanguageState();
            if (!Foyer.DoMainMenu || GameManager.Instance.IsLoadingLevel)
            {
                CloseNativeNetworkMenu(false);
                return;
            }
            networkMainMenu.NewGameButton.GUIManager.UIScale = Pixelator.Instance.ScaleTileScale / 3f;
            LayoutNativeNetworkMenu();
            RefreshSteamRoomPage();
            TickSteamBoardPage();
            TickSteamBrowserPage();
            TickSteamCreatePage();
            LayoutSteamBoard();
            LayoutBrowser();
            networkLobbyNavigation.Refresh(networkMenu);
            TickAddressClipboardShortcuts();
            if (networkMenuView == NetworkMenuView.Steam && IsClient && clientTeamEntryGranted
                && mySlot > 0 && link == LinkState.Connected)
            {
                foyerLobbyCollapsed = true;
                EnterFoyerFromNetworkMenu();
                return;
            }
            if (TryConsumeNetworkPanelEscape()) return;
            if (Input.GetKeyDown(KeyCode.Escape) || (BraveInput.PlayerlessInstance != null
                && BraveInput.PlayerlessInstance.ActiveActions != null
                && BraveInput.PlayerlessInstance.ActiveActions.CancelAction.WasPressed))
            {
                BackFromNetworkMenu();
                return;
            }
            if (networkMenuView != NetworkMenuView.Connecting) return;
            if (steamJoining && !(mySlot > 0 && link == LinkState.Connected))
            {
                // Steam 加入的进度由 lobby 状态机报告；IP 那条链路的判据不适用于它。
                // 失败必须说清楚（2026-09-19 用户反馈"P2P 连接失败没有提示"）：
                // steamError（如 P2P connect fail）优先；状态机 Suspended 明说失败；
                // 一直没动静则按超时提示。返回键始终可以取消（会顺手离开房间）。
                networkConnectedAt = -1f;
                string steamLine;
                if (!string.IsNullOrEmpty(steamError))
                    steamLine = steamError;
                // Suspended 之后 bridge 会自动进入重连（Reconnecting），失败文案要覆盖两个状态：
                // 告诉玩家"失败了，正在自动重试"，返回键随时可以取消。
                else if (steamLobby != null && (steamLobby.Phase == SteamLobbyPhase.Suspended
                    || steamLobby.Phase == SteamLobbyPhase.Reconnecting))
                    steamLine = MenuText("STEAM P2P CONNECTION FAILED - RETRYING (BACK TO CANCEL)",
                        "Steam P2P 连接失败，正在重试（返回取消）");
                else if (Time.unscaledTime - networkConnectStarted > SteamJoinTimeoutSeconds)
                    steamLine = MenuText("STEAM P2P CONNECTION TIMED OUT - GO BACK AND RETRY",
                        "Steam P2P 连接超时，请返回重试");
                else
                    steamLine = SteamStatusText();
                networkMenuStatus.Text = steamLine;
                return;
            }
            if (mySlot > 0 && link == LinkState.Connected)
            {
                if (!clientTeamEntryGranted && !clientRecoveryRequired && !clientHostResumeRequired && !sessionStarted)
                {
                    ShowTeamRoom();
                    return;
                }
                if (clientHostResumeRequired && clientHostCheckpoint == null)
                {
                    networkConnectedAt = -1f;
                    networkMenuStatus.Text = MenuText("RECEIVING HOST CHECKPOINT",
                        "\u6b63\u5728\u63a5\u6536\u4e3b\u673a\u68c0\u67e5\u70b9");
                    return;
                }
                if (clientRecoveryRequired && !clientHostResumeRequired)
                {
                    TryMatchCrossTransportClientJournal();
                    string problem = null;
                    Guid host = ParticipantForSlot(0);
                    if (pendingClientJournal == null)
                    {
                        if (availableClientJournal != null && !availableClientJournal.ended
                            && (!sessionStarted || currentFloorDescriptor == null || host == Guid.Empty))
                            problem = MenuText("VERIFYING PREVIOUS RUN", "\u6b63\u5728\u6838\u5bf9\u4e0a\u4e00\u5c40");
                        else
                            problem = MenuText("MATCHING RECOVERY FILE REQUIRED",
                                "\u7f3a\u5c11\u672c\u5c40\u5bf9\u5e94\u7684\u6062\u590d\u5b58\u6863");
                    }
                    else if (pendingClientJournal.identity != participantId
                        || pendingClientJournal.slot != mySlot)
                        problem = MenuText("MATCHING RECOVERY FILE REQUIRED",
                            "\u7f3a\u5c11\u672c\u5c40\u5bf9\u5e94\u7684\u6062\u590d\u5b58\u6863");
                    else if (!sessionStarted || currentFloorDescriptor == null || host == Guid.Empty)
                        problem = MenuText("VERIFYING PREVIOUS RUN", "\u6b63\u5728\u6838\u5bf9\u4e0a\u4e00\u5c40");
                    else if (pendingClientJournal.host != host)
                        problem = MenuText("RECOVERY FILE BELONGS TO ANOTHER HOST",
                            "\u6062\u590d\u5b58\u6863\u4e0e\u5f53\u524d\u4e3b\u673a\u4e0d\u5339\u914d");
                    else if (pendingClientJournal.epoch != sessionEpoch || pendingClientJournal.floor > myFloor)
                        problem = MenuText("HOST RUN DOES NOT MATCH RECOVERY FILE",
                            "\u4e3b\u673a\u5bf9\u5c40\u4e0e\u6062\u590d\u5b58\u6863\u4e0d\u5339\u914d");
                    if (problem != null)
                    {
                        networkConnectedAt = -1f;
                        networkMenuStatus.Text = problem;
                        return;
                    }
                }
                networkMenuStatus.Text = MenuText("CONNECTED", "\u5df2\u8fde\u63a5");
                if (networkConnectedAt < 0f) networkConnectedAt = Time.unscaledTime;
                if (Time.unscaledTime - networkConnectedAt > 0.35f)
                {
                    foyerLobbyCollapsed = true;
                    EnterFoyerFromNetworkMenu();
                }
                return;
            }
            networkConnectedAt = -1f;
            // R13.4：Steam 客户端在房间里等房主开始——这句话必须说清楚，否则玩家看到
            // "正在连接"会以为是自己网络的问题（房主此时还在房间页邀请好友）。
            if (activeTransportKind == TransportKind.Steam && steamLobby != null
                && steamLobby.CurrentLobbyId.Length > 0)
            {
                networkMenuStatus.Text = steamLobby.Phase == SteamLobbyPhase.LobbyReady
                    ? MenuText("IN THE ROOM - WAITING FOR THE HOST TO START",
                        "\u5df2\u8fdb\u5165\u623f\u95f4\uff0c\u7b49\u5f85\u4e3b\u673a\u5f00\u59cb\u6e38\u620f")
                    : MenuText("CONNECTING OVER STEAM P2P", "\u6b63\u5728\u901a\u8fc7 Steam P2P \u8fde\u63a5");
                return;
            }
            networkMenuStatus.Text = !string.IsNullOrEmpty(linkError)
                ? linkError == "Session full (4/4)." ? MenuText("ROOM FULL (4/4)", "\u623f\u95f4\u5df2\u6ee1 (4/4)") : linkError
                : Time.unscaledTime - networkConnectStarted > PeerTimeout
                    ? MenuText("NO RESPONSE FROM HOST", "\u4e3b\u673a\u6682\u65e0\u54cd\u5e94")
                    : MenuText("CONNECTING TO ", "\u6b63\u5728\u8fde\u63a5 ") + manualPeer;
        }

        private void ClearNativeNetworkMenu()
        {
            CloseNativeNetworkMenu(false);
            if (networkMenu != null) UnityEngine.Object.Destroy(networkMenu.gameObject);
            if (networkInputMaterial != null) UnityEngine.Object.Destroy(networkInputMaterial);
            networkMenu = null;
            networkInputMaterial = null;
            networkMainMenu = null;
            // 大厅控件挂在 networkMenu 下，面板销毁后要重建（懒建标志一并复位）。
            steamBoardControlsBuilt = false;
            steamBoardSlotBg = null;
            steamBoardSlotIcon = null;
            steamBoardSlotName = null;
            steamBoardSlotRole = null;
            teamRoomNotice = null;
            networkSteamCopyButton = null;
            networkSteamRoomNameInput = null;
            networkSteamRoomRows = null;
            browserSearch = null;
            browserIcons = null;
            browserSearchIcon = browserStateIcon = null;
            browserJoin = browserPrevious = browserNext = browserJoinable = browserCompatible = browserDistance = null;
            browserDetails = null;
            menuBackdrop = menuTopBand = menuBottomBand = menuDivider = menuGate = null;
            menuSubtitle = menuFieldTitle = menuVisibilityTitle = menuFacts = menuGateCaption = null;
            menuIpTab = menuRoomIdButton = null;
            ClearBrowserPresentation();
        }
    }
}
