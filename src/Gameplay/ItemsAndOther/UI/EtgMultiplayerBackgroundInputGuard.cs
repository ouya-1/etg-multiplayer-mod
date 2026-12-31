using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // 背景运行（Awake 里 Application.runInBackground = true）是联机必需的：切出去的窗口也要
    // 继续跑网络与模拟。但 ETG 把鼠标当输入源，未聚焦的窗口同样会跟着鼠标转准星、滚轮切枪
    // （2026-10-19 用户实测；滚轮绑定见 decompiled/GungeonActions.cs:519-520，瞄准见
    // decompiled/PlayerController.cs:6697 的 Input.mousePosition）。
    //
    // 这里在**未聚焦**时只做两件事，聚焦时完全走原逻辑：
    //   * BraveInput.IsKeyboardAndMouse() 返回 false：瞄准回退到手柄零向量，滚轮切枪被忽略；
    //   * CameraController.GetCoreOffset 的 allowAimOffset 强制 false：镜头不再朝鼠标偏。
    // 只影响输入表现，不影响后台模拟、网络和伤害判定。
    // 默认开启；ETGM_BACKGROUND_INPUT_GUARD=0 可关。
    public partial class EtgMultiplayerPlugin : ReconnectWait.IHost
    {
        private readonly ReconnectWait reconnectWait = new ReconnectWait();

        bool ReconnectWait.IHost.WaitClient { get { return IsClient; } }

        int ReconnectWait.IHost.ActiveWaitFloor() { return ActiveReconnectWaitFloor(); }

        private int ActiveReconnectWaitFloor()
        {
            if (!sessionStarted || localSessionLeftNatively || pendingFoyerRestart
                || NativeBreachReturnSignal() != null
                || gameOverRequested || settlementPending || settlementFinalized || settlementVisible
                || IsHostOrClientLoading() || GameManager.Instance.IsFoyer
                || GameManager.Instance.PrimaryPlayer == null || (lobbyLoadMembers != 0 && !lobbyGameplayBegun)) return 0;
            if (!IsClient) return hosting ? hostFloorCounter : 0;
            return mySlot != 0 && !clientRecoveryRequired && !clientHostResumeRequired
                && ClientFloorEstablished() ? myFloor : 0;
        }

        bool ReconnectWait.IHost.WaitTargetDone(object candidate, int floor)
        {
            Peer target = (Peer)candidate;
            Peer seat, live;
            return !participants.TryGetValue(target.participantId, out seat) || seat != target
                || (peers.TryGetValue(target.handle, out live) && live == target
                    && !live.recoveryRequired && !live.hostResumeRequired && !live.transportRecoveryPending
                    && live.loadedFloor == floor);
        }

        PlayerController ReconnectWait.IHost.PrepareWaitInput(ref GameObject clock)
        {
            if (clock == null)
            {
                clock = new GameObject("EtgmReconnectWaitClock");
                clock.transform.SetParent(transform, false);
            }
            return GameManager.Instance.PrimaryPlayer;
        }

        void ReconnectWait.IHost.LockWaitInput(GameObject clock, PlayerController player)
        {
            player.SetInputOverride(ReconnectWait.InputKey);
            BraveTime.SetTimeScaleMultiplier(0f, clock);
        }

        void ReconnectWait.IHost.UnlockWaitInput(GameObject clock, PlayerController player)
        {
            BraveTime.ClearMultiplier(clock);
            if (player != null) player.ClearInputOverride(ReconnectWait.InputKey);
        }

        void ReconnectWait.IHost.AdvanceWaitRevision() { rosterAnnouncements.AdvanceMembershipRevision(); }
        void ReconnectWait.IHost.BroadcastWaitDecision() { BroadcastRoster(); }

        // Reuse #1822 for grace-period warnings. Only a retained seat with no live attachment
        // offers a pause; don't confuse an early warning, a released seat or a new identity with it.
        bool ReconnectWait.IHost.DrawWaitOverlay(ReconnectWait wait)
        {
            int choices = 0;
            if (wait.Slot == 0)
            {
                if (IsClient || !hosting || !sessionStarted) return false;
                foreach (Peer seat in participants.Values)
                    if (seat.assignedSlot > 0 && !peers.ContainsKey(seat.handle)) choices |= 1 << seat.assignedSlot;
                if (choices == 0) return false;
            }
            int generation = ActiveReconnectWaitFloor();
            if (generation == 0 || IsBlockingOverlayUiOpen() || noticeClickBlockClock.IsBlocked(Time.unscaledTime)
                || (wait.Slot == 0 && !NativeFloorReady(currentFloorDescriptor))) return false;
            float scale = HudScale();
            float width = Mathf.Min(460f * scale, Screen.width - 40f * scale);
            Rect box = UiSkin.BannerRect(Screen.width * 0.5f, Screen.height * 0.28f, width, 72f * scale);
            int font = Mathf.Max(13, Mathf.RoundToInt(14f * scale));
            string text = wait.Slot == 0 ? MenuText("World running · disconnected seats reserved", "世界继续运行 · 已为掉线队友保座")
                : MenuText("World paused · waiting for ", "世界已暂停 · 等待回归：") + DisplayName(wait.Slot);
            UiSkin.DrawBanner(box, text, font);
            float y = box.yMax;
            if (wait.Slot == 0)
            {
                for (int i = 1; i <= MaxPeers; i++)
                {
                    if ((choices & (1 << i)) == 0) continue;
                    string label = MenuText("Pause for ", "暂停等待 ") + slotLabels[i] + " · " + DisplayName(i);
                    if (UiSkin.DrawButton(new Rect(box.x, y, width, 28f * scale), label, font))
                    {
                        Peer target = participants[ParticipantForSlot(i)];
                        wait.PauseFor(this, target, (byte)i, generation);
                        BroadcastRoster();
                        return true;
                    }
                    y += 30f * scale;
                }
            }
            else if (!IsClient)
            {
                if (UiSkin.DrawButton(new Rect(box.x, y, width, 28f * scale), MenuText("Continue now", "立即继续"), font))
                {
                    wait.Clear(this);
                    BroadcastRoster();
                    return true;
                }
                y += 30f * scale;
            }
            if (UiSkin.DrawButton(new Rect(box.x + width * 0.25f, y, width * 0.5f, 28f * scale),
                MenuText("Leave Session", "退出联机"), font))
            {
                noticeClickBlockClock.BlockAfterExitClick(Time.unscaledTime);
                LeaveMultiplayerToMainMenu();
            }
            return true;
        }

        internal static readonly bool backgroundInputGuard =
            Environment.GetEnvironmentVariable("ETGM_BACKGROUND_INPUT_GUARD") != "0";

        private static bool BackgroundInputGuardActive()
        {
            return backgroundInputGuard && !Application.isFocused;
        }

        // 焦点状态变化只记一行：用户复现时能直接在日志里看到守卫有没有真正生效。
        private static bool backgroundGuardActive, backgroundGuardLogged;
        private static void BackgroundNote()
        {
            bool active = BackgroundInputGuardActive();
            if (backgroundGuardLogged && active == backgroundGuardActive) return;
            backgroundGuardActive = active; backgroundGuardLogged = true;
            EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
            if (plugin != null)
                plugin.LogBoth("BACKGROUND-INPUT-GUARD " + (active ? "active" : "inactive")
                    + " focused=" + (Application.isFocused ? 1 : 0));
        }

        private void InstallBackgroundInputGuard(Harmony harmony)
        {
            if (!backgroundInputGuard) return;
            int installed = 0;
            try
            {
                MethodInfo device = AccessTools.Method(typeof(BraveInput), "IsKeyboardAndMouse",
                    new Type[] { typeof(bool) });
                if (device != null)
                {
                    harmony.Patch(device, prefix: new HarmonyMethod(
                        typeof(EtgMultiplayerPlugin).GetMethod("BackgroundDevicePrefix",
                            BindingFlags.Static | BindingFlags.NonPublic)));
                    installed++;
                }
            }
            catch (Exception e) { LogBoth("Background device patch failed: " + e.Message); }
            try
            {
                MethodInfo camera = AccessTools.Method(typeof(CameraController), "GetCoreOffset",
                    new Type[] { typeof(Vector2), typeof(bool), typeof(bool) });
                if (camera != null)
                {
                    harmony.Patch(camera, prefix: new HarmonyMethod(
                        typeof(EtgMultiplayerPlugin).GetMethod("BackgroundCameraPrefix",
                            BindingFlags.Static | BindingFlags.NonPublic)));
                    installed++;
                }
            }
            catch (Exception e) { LogBoth("Background camera patch failed: " + e.Message); }
            try
            {
                MethodInfo aim = AccessTools.Method(typeof(PlayerController), "DetermineAimPointInWorld",
                    Type.EmptyTypes);
                if (aim != null)
                {
                    harmony.Patch(aim, prefix: new HarmonyMethod(
                        typeof(EtgMultiplayerPlugin).GetMethod("BackgroundAimPrefix",
                            BindingFlags.Static | BindingFlags.NonPublic)));
                    installed++;
                }
            }
            catch (Exception e) { LogBoth("Background aim patch failed: " + e.Message); }
            LogBoth("BACKGROUND-INPUT-GUARD installed=" + installed + "/3 enabled=" + backgroundInputGuard);
        }

        private static bool BackgroundDevicePrefix(ref bool __result)
        {
            BackgroundNote();
            if (!BackgroundInputGuardActive()) return true;
            __result = false;
            return false;
        }

        // 瞄准单独兜一层：即使有别的路径不经过 IsKeyboardAndMouse，未聚焦时也不再按
        // Input.mousePosition 重算准星，直接沿用上一次的 unadjustedAimPoint（不写坐标）。
        private static FieldInfo backgroundAimField;
        private static bool BackgroundAimPrefix(PlayerController __instance, ref Vector3 __result)
        {
            BackgroundNote();
            if (!BackgroundInputGuardActive()) return true;
            if (backgroundAimField == null)
                backgroundAimField = AccessTools.Field(typeof(PlayerController), "unadjustedAimPoint");
            __result = backgroundAimField != null
                ? (Vector3)backgroundAimField.GetValue(__instance)
                : new Vector3(__instance.CenterPosition.x, __instance.CenterPosition.y, 0f);
            return false;
        }

        private static void BackgroundCameraPrefix(ref bool allowAimOffset)
        {
            BackgroundNote();
            if (BackgroundInputGuardActive()) allowAimOffset = false;
        }

        // CacheCensus resolves this exact nested type and its declared browserFiltered field.
        internal sealed class BrowserUiDisplayState
        {
            internal readonly System.Collections.Generic.List<SteamRoomListing> browserFiltered =
                new System.Collections.Generic.List<SteamRoomListing>();
            internal dfLabel[] browserColumnTitles;
            internal dfLabel[,] browserCells;
            internal dfLabel browserDetailTitle, browserPageLabel, browserEmptyLabel;
            internal dfTextureSprite browserSelection;
            internal dfTextureSprite[] browserRowLines;
            internal string browserSelectedId = "";
            internal string browserSearchTerm = "", browserSearchApplied = "";
            internal float browserSearchDueAt = -1f;
            internal uint browserFilterRevision = uint.MaxValue;
        }

        private readonly RoomBrowserPresentation.BrowserControlsManager browserControls =
            new RoomBrowserPresentation.BrowserControlsManager();
        private readonly BrowserUiDisplayState browserUiDisplayState = new BrowserUiDisplayState();
        private dfButton browserJoin { get { return browserControls.Join; } }

        private void EnsureBrowserControls() { RoomBrowserPresentation.EnsureBrowserControls(new RoomBrowserHost(this)); }
        private void SetBrowserControlsVisible(bool visible)
        {
            RoomBrowserPresentation.SetBrowserControlsVisible(browserControls, browserUiDisplayState, visible);
        }
        private void LayoutBrowser(LobbyLayout page, float width, Vector2 screen, float s)
        {
            RoomBrowserPresentation.LayoutBrowser(new RoomBrowserHost(this), page, width, screen, s);
        }
        private void UpdateBrowser() { RoomBrowserPresentation.UpdateBrowser(new RoomBrowserHost(this)); }
        private void SelectBrowserRow(int visibleIndex)
        {
            RoomBrowserPresentation.SelectBrowserRow(browserControls, browserUiDisplayState, visibleIndex);
        }
        private void ClearBrowserPresentation() { RoomBrowserPresentation.ClearBrowserPresentation(browserUiDisplayState); }
        private bool IsBrowserModsDialogOpen { get { return browserControls.IsModDialogOpen; } }
        private void CloseBrowserModsDialog(bool returnFocus) { browserControls.CloseModDialog(returnFocus); }

        // A borrowed view: menu widgets, directory and browser state keep their existing owners.
        internal struct RoomBrowserHost
        {
            private readonly EtgMultiplayerPlugin owner;
            internal RoomBrowserHost(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal RoomBrowserPresentation.BrowserControlsManager Controls { get { return owner.browserControls; } }
            internal BrowserUiDisplayState Display { get { return owner.browserUiDisplayState; } }
            internal dfPanel Menu { get { return owner.networkMenu; } }
            internal dfButton Template { get { return owner.networkMainMenu.NewGameButton; } }
            internal dfAtlas InputAtlas { get { return owner.networkAddressInput.Atlas; } }
            internal dfButton[] RoomRows { get { return owner.networkSteamRoomRows; } }
            internal dfButton Create { get { return owner.networkSteamCreateButton; } }
            internal dfButton Browse { get { return owner.networkSteamBrowseButton; } }
            internal dfLabel Status { get { return owner.networkSteamStatus; } }
            internal dfTextureSprite Gate { get { return owner.menuGate; } }
            internal float PanelScale { get { return PanelLayoutScale(Menu.Size); } }

            internal System.Collections.Generic.List<SteamRoomListing> Rooms { get { return owner.directoryRooms; } }
            internal uint Revision { get { return owner.directoryRevision; } }
            internal bool OnlyJoinable { get { return owner.directoryOnlyJoinable; } set { owner.directoryOnlyJoinable = value; } }
            internal bool OnlyCompatible { get { return owner.directoryOnlyCompatible; } set { owner.directoryOnlyCompatible = value; } }
            internal bool Nearby { get { return owner.directoryNearby; } set { owner.directoryNearby = value; } }
            internal bool Friends { get { return owner.directoryFriends; } }
            internal bool Busy { get { return owner.directoryBusy; } }
            internal bool Validating { get { return owner.directoryJoinTarget.Length > 0; } }
            internal bool Stale { get { return owner.directoryStale; } }
            internal float CompletedAt { get { return owner.directoryCompletedAt; } }
            internal string CompletedClock { get { return owner.directoryCompletedClock; } }
            internal string Error { get { return owner.directoryError; } }
            internal bool NeedsRepair { get { return owner.steamAvailabilityReason == SteamGameBridge.InstallFailure; } }
            internal string AvailabilityDetail() { return owner.SteamAvailabilityDetail(); }
            internal void RequestDirectory() { owner.RequestSteamDirectory(true); }
            internal void VerifyRoom(string id) { owner.JoinDirectoryRoom(id); }

            internal static float Now { get { return Time.unscaledTime; } }
            internal static bool English { get { return !UiLanguageIsChinese(); } }
            internal static string Text(string english, string chinese) { return MenuText(english, chinese); }
            internal static string Fit(dfLabel label, string text) { return FitLobbyLabel(label, text); }
            internal string Difficulty(byte code) { return owner.FormatDifficultyPresetLabel(code); }
            internal static string VersionText(SteamRoomListing room, bool english)
            {
                return room.VersionText(english, ActiveSteamTransportCapability, RecoveryFormat);
            }

            internal dfButton Button(string name, MouseEventHandler click) { return owner.CreateNetworkMenuButton(name, click); }
            internal dfLabel Label(string name) { return owner.CreateNetworkMenuLabel(name); }
            internal Texture2D Sprite(string name) { return owner.LobbySprite(name, true); }
            internal dfTextureSprite Decor(string name, Color color) { return LobbyImage(Menu, name, Texture2D.whiteTexture, color); }
            internal LobbyBoardPort.Frame MakeDialogFrame(dfPanel parent, string name)
            {
                return LobbyBoardPort.LobbyMakeFrame(parent, name, UiTheme.Brass, UiTheme.Band, true);
            }
            internal static void PlaceFrame(LobbyBoardPort.Frame frame, float x, float y, float w, float h, float s)
            {
                LobbyBoardPort.LobbyPlaceFrame(frame, x, y, w, h, s);
            }
            internal dfButton DialogButton(dfPanel dialog, string name, MouseEventHandler click, bool primary)
            {
                dfButton button = dialog.AddControl<LobbyMenuButton>();
                button.name = name;
                button.Font = Template.Font;
                button.Pivot = dfPivotPoint.TopLeft;
                button.AutoSize = false;
                button.IsInteractive = button.CanFocus = true;
                button.Click += click;
                LobbyButtonStyle(button, InputAtlas, "input-fill", primary ? LobbyButtonKind.Primary : LobbyButtonKind.Secondary);
                return button;
            }
            internal dfLabel DialogLabel(dfPanel dialog, string name, float pixels)
            {
                dfLabel label = dialog.AddControl<dfLabel>();
                label.name = name;
                LabelFont.Apply(label, Template.Font);
                label.Pivot = dfPivotPoint.TopLeft;
                label.VerticalAlignment = dfVerticalAlignment.Middle;
                LobbyLabelStyle(label, pixels);
                return label;
            }
            internal void LayoutMenu() { owner.LayoutMenuPresentation(); }
            internal static void StyleInput(dfTextbox box) { LobbyInputStyle(box); }
            internal static void Place(dfControl c, float x, float y, float w, float h, float s) { LobbyPlace(c, x, y, w, h, s); }
            internal static float PixelsPerUnit(dfControl c) { return LobbyPixelsPerUnit(c); }
            internal static void LabelMetrics(dfLabel label, float pixels) { LobbyLabelMetrics(label, pixels); }
            internal static void StyleLabel(dfLabel label, float pixels) { LobbyLabelStyle(label, pixels); }
            internal static void Heading(dfLabel label, float pixels) { LobbyHeading(label, pixels); }
            internal void SyncSearchRing(dfControl search, float s) { LobbySyncRing(owner.menuSearchRing, search, s); }
            internal void Check(dfButton button, bool on, string text)
            {
                owner.SetLobbyCheck(button, on ? LobbyCheckState.Checked : LobbyCheckState.Unchecked, text, true);
            }
            internal void Secondary(dfButton button, string sprite = null)
            {
                owner.LobbyActionStyle(button, LobbyButtonKind.Secondary, sprite, sprite != null);
            }
            internal void StyleRow(dfButton button) { owner.LobbyActionStyle(button, LobbyButtonKind.Row); }
            internal void Frames(LobbyLayout page, float top, float left, float listWidth, float s)
            {
                LobbyPlaceFrame(owner.menuListFrame, LobbyMetrics.LobbyMargin, top, page.LeftWidth, page.Bottom - top, s);
                LobbyPlaceFrame(owner.menuDetailFrame, page.RightX, top, page.RightWidth, page.Bottom - top, s);
                LobbyPlaceRaw(owner.menuHeaderRule, left * s, (top + 38) * s, listWidth * s, LobbyLine(s));
            }
        }
    }
}
