using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace EtgMultiplayer
{
    // 四格“等待玩家加入”面板的一格数据。主菜单的 Steam 大厅从 Steam 名单构建，
    // 绘制只认这份结构（空位格直接显示素材原字“等待玩家加入...”）。
    public struct LobbyBoardEntry
    {
        public bool Present;
        public string Name;
        public bool Host;
        public bool Self;
        public bool Reconnecting;
        public PeerTransportOrigin Origin;
    }

    // 主菜单 Steam 房间页的**四格大厅**（2026-09-19 三轮重做：dfGUI 原生控件）。
    // 上一版是 IMGUI 浮层：菜单指针画在 dfGUI 层、IMGUI 永远盖在其上——指针被面板
    // 挡住、点击定位跟菜单层对不上（用户实测“指针位于菜单之下，根本点不到”），字体
    // 也与游戏 UI 不统一。现在整页用 dfGUI 重建：复制/邀请/开始/离开/返回是原生按钮
    // （指针、点击、键盘导航全部走游戏自己的 UI 栈，与加入页同观感），四个格子用
    // 素材条带（dfTextureSprite 直接吃原始 Texture）+ 原生名字标签；素材加载失败时
    // 退回一行文字名单，大厅不能白屏。
    public partial class EtgMultiplayerPlugin
    {
        private bool SteamBoardActive()
        {
            return Foyer.DoMainMenu && networkMenuView == NetworkMenuView.Steam
                && TeamRoomOpen();
        }

        // ---- 大厅控件（CreateNativeNetworkMenu 里懒建一次）------------------------
        private dfTextureSprite[] steamBoardSlotBg;
        private dfTextureSprite[] steamBoardSlotIcon;
        private dfLabel[] steamBoardSlotName;
        private dfLabel[] steamBoardSlotRole;
        // 每格是一张带框卡片：steamBoardCards[slot] 的 Fill 就是上面那块盖字底，Edge 是 1 像素描边
        // （自己的卡黄铜、其余 Border）；顶上一条槽位色，右上角「重连中」天蓝小标签。
        private LobbyFrame[] steamBoardCards;
        private dfTextureSprite[] steamBoardSlotStrip;
        private dfTextureSprite[] steamBoardChipBg;
        private dfLabel[] steamBoardChipText;
        private dfLabel teamRoomNotice;
        private dfButton networkMidRunJoinButton;
        private dfButton networkFriendlyGoopButton;
        private dfButton networkLanCopyButton;
        private dfButton networkLanSwitchButton;
        private float lanCopyFeedbackUntil;
        private bool steamBoardControlsBuilt;
        private bool steamBoardUsingFallback;
        // 单设备预览：cfgDebugFakeJoin 打开后 F7/F8 增减假人格子（只改显示，不进会话）。
        private int steamBoardFakeCount;

        private void EnsureSteamBoardControls()
        {
            if (steamBoardControlsBuilt || networkMenu == null) return;
            steamBoardControlsBuilt = true;
            teamRoomNotice = CreateNetworkMenuLabel("EtgmTeamNotice", 0f, 60f);
            teamRoomNotice.IsVisible = false;
            // 复制房间号：房间号 19 位数字没法口述/手抄，一键进系统剪贴板（Win32 优先）。
            networkSteamCopyButton = CreateNetworkMenuButton("EtgmSteamCopy", 224f, delegate
            {
                if (networkMenuView != NetworkMenuView.Steam || !TeamRoomOpen()) return;
                ScanFoyerLanAddresses();
                string address = SteamHasLobby ? steamLobby.CurrentLobbyId
                    : IsClient ? ipField : foyerLanAddresses.Count > 0 ? foyerLanAddresses[foyerLanIndex] + ":" + boundPort : "";
                if (address.Length > 0 && ClipboardBridge.SetText(address))
                    steamBoardCopyFeedbackUntil = Time.unscaledTime + 2f;
            });
            networkLanCopyButton = CreateNetworkMenuButton("EtgmLanCopy", 224f, delegate
            {
                if (networkMenuView != NetworkMenuView.Steam || !TeamRoomOpen()) return;
                ScanFoyerLanAddresses();
                string lanAddr = foyerLanAddresses.Count > 0 ? foyerLanAddresses[foyerLanIndex] + ":" + boundPort : "";
                if (lanAddr.Length > 0 && ClipboardBridge.SetText(lanAddr))
                    lanCopyFeedbackUntil = Time.unscaledTime + 2f;
            });
            networkLanCopyButton.IsVisible = false;
            networkLanSwitchButton = CreateNetworkMenuButton("EtgmLanSwitch", 224f, delegate
            {
                if (networkMenuView != NetworkMenuView.Steam || !TeamRoomOpen()) return;
                ScanFoyerLanAddresses();
                if (foyerLanAddresses.Count > 1)
                {
                    foyerLanIndex = (foyerLanIndex + 1) % foyerLanAddresses.Count;
                    lanCopyFeedbackUntil = 0f;
                }
            });
            networkLanSwitchButton.IsVisible = false;
            EnsureMidRunJoinButton();
            steamBoardSlotBg = new dfTextureSprite[SteamLobbySession.Capacity];
            steamBoardSlotIcon = new dfTextureSprite[SteamLobbySession.Capacity];
            steamBoardSlotName = new dfLabel[SteamLobbySession.Capacity];
            steamBoardSlotRole = new dfLabel[SteamLobbySession.Capacity];
            steamBoardCards = new LobbyFrame[SteamLobbySession.Capacity];
            steamBoardSlotStrip = new dfTextureSprite[SteamLobbySession.Capacity];
            steamBoardChipBg = new dfTextureSprite[SteamLobbySession.Capacity];
            steamBoardChipText = new dfLabel[SteamLobbySession.Capacity];
            for (int slot = 0; slot < SteamLobbySession.Capacity; slot++)
            {
                // 占用格的“盖字底”：旧素材格子里印着“等待玩家加入...”原字，有人进来时要先用底色盖掉再叠名字；
                // 现在整格是一张带框卡片（底色 SurfaceRaised + 1 像素描边 + 四角铆钉），底色仍是 steamBoardSlotBg。
                LobbyFrame card = LobbyMakeFrame(networkMenu, "EtgmBoardCard" + slot, UiTheme.Border,
                    UiTheme.SurfaceRaised, true);
                LobbyShowFrame(card, false);
                steamBoardCards[slot] = card;
                steamBoardSlotBg[slot] = card.Fill;
                dfTextureSprite strip = LobbyImage(networkMenu, "EtgmBoardSlotStrip" + slot,
                    Texture2D.whiteTexture, UiTheme.Border);
                strip.IsVisible = false;
                steamBoardSlotStrip[slot] = strip;
                dfTextureSprite chipBg = LobbyImage(networkMenu, "EtgmBoardSlotChipBg" + slot,
                    Texture2D.whiteTexture, UiTheme.Sky);
                chipBg.IsVisible = false;
                steamBoardChipBg[slot] = chipBg;
                dfLabel chipText = CreateNetworkMenuLabel("EtgmBoardSlotChip" + slot, 0f, 22f);
                chipText.WordWrap = false;
                chipText.TextAlignment = TextAlignment.Center;
                chipText.VerticalAlignment = dfVerticalAlignment.Middle;
                chipText.IsVisible = false;
                steamBoardChipText[slot] = chipText;
                dfTextureSprite icon = networkMenu.AddControl<dfTextureSprite>();
                icon.name = "EtgmBoardSlotIcon" + slot;
                icon.IsInteractive = icon.CanFocus = false;
                icon.IsVisible = false;
                icon.Size = new Vector2(20f, 20f);
                steamBoardSlotIcon[slot] = icon;
                dfLabel name = CreateNetworkMenuLabel("EtgmBoardSlotName" + slot, 0f, 24f);
                name.WordWrap = false;
                name.TextAlignment = TextAlignment.Center;
                name.VerticalAlignment = dfVerticalAlignment.Middle;
                name.IsVisible = false;
                steamBoardSlotName[slot] = name;
                dfLabel role = CreateNetworkMenuLabel("EtgmBoardSlotRole" + slot, 0f, 22f);
                role.WordWrap = false;
                role.IsVisible = false;
                steamBoardSlotRole[slot] = role;
            }
        }

        private void EnsureMidRunJoinButton()
        {
            if (networkMidRunJoinButton != null || networkMenu == null) return;
            networkMidRunJoinButton = CreateNetworkMenuButton("EtgmMidRunJoin", 112f, delegate
            {
                bool onBoard = networkMenuView == NetworkMenuView.Steam && TeamRoomOpen();
                bool onSetup = networkMenuView == NetworkMenuView.SteamCreate
                    || networkMenuView == NetworkMenuView.Choose;
                if (!onBoard && !onSetup) return;
                ToggleAllowMidRunJoin();
            });
            networkMidRunJoinButton.Text = MenuText("MID-RUN JOIN", "允许中途加入");
            networkMidRunJoinButton.IsVisible = false;
            if (networkFriendlyGoopButton == null)
            {
                networkFriendlyGoopButton = CreateNetworkMenuButton("EtgmFriendlyGoop", 112f, delegate
                {
                    if (networkMenuView != NetworkMenuView.Steam || !TeamRoomOpen()) return;
                    ToggleFriendlyGoopDamageRule();
                });
                networkFriendlyGoopButton.Text = MenuText("FRIENDLY GOOP DMG", "友方火毒伤害");
                networkFriendlyGoopButton.IsVisible = false;
            }
        }

        private void HideSteamBoardControls()
        {
            if (teamRoomNotice != null) teamRoomNotice.IsVisible = false;
            if (networkMidRunJoinButton != null && networkMenuView != NetworkMenuView.SteamCreate
                && networkMenuView != NetworkMenuView.Choose)
                networkMidRunJoinButton.IsVisible = false;
            if (networkFriendlyGoopButton != null) networkFriendlyGoopButton.IsVisible = false;
            if (networkLanCopyButton != null) networkLanCopyButton.IsVisible = false;
            if (networkLanSwitchButton != null) networkLanSwitchButton.IsVisible = false;
            steamBoardUsingFallback = false;
            if (steamBoardSlotBg != null)
                for (int slot = 0; slot < steamBoardSlotBg.Length; slot++)
                    if (steamBoardSlotBg[slot] != null) steamBoardSlotBg[slot].IsVisible = false;
            if (steamBoardCards != null)
                foreach (LobbyFrame card in steamBoardCards) LobbyShowFrame(card, false);
            if (steamBoardSlotStrip != null)
                foreach (dfTextureSprite strip in steamBoardSlotStrip)
                    if (strip != null) strip.IsVisible = false;
            if (steamBoardChipBg != null)
                foreach (dfTextureSprite chip in steamBoardChipBg)
                    if (chip != null) chip.IsVisible = false;
            if (steamBoardChipText != null)
                foreach (dfLabel chip in steamBoardChipText)
                    if (chip != null) chip.IsVisible = false;
            if (steamBoardSlotName != null)
                for (int slot = 0; slot < steamBoardSlotName.Length; slot++)
                    if (steamBoardSlotName[slot] != null) steamBoardSlotName[slot].IsVisible = false;
            if (steamBoardSlotIcon != null)
                foreach (dfTextureSprite icon in steamBoardSlotIcon)
                    if (icon != null) icon.IsVisible = false;
            if (steamBoardSlotRole != null)
                foreach (dfLabel role in steamBoardSlotRole)
                    if (role != null) role.IsVisible = false;
            if (networkSteamMembers != null) networkSteamMembers.IsVisible = false;
        }

        // 房间开着时的每帧刷新：名单（成员进出是异步的）、复制反馈、开始按钮状态、假人。
        private void TickSteamBoardPage()
        {
            if (networkMenuView != NetworkMenuView.Steam) return;
            if (!TeamRoomOpen()) return;
            EnsureSteamBoardControls();
            bool dualStackHost = !IsClient && SteamHasLobby && UsesUdpTransport;
            if (networkSteamCopyButton != null)
                networkSteamCopyButton.Text = Time.unscaledTime < steamBoardCopyFeedbackUntil
                    ? MenuText("COPIED", "已复制 ✓")
                    : SteamHasLobby ? MenuText("COPY ROOM ID", "复制房间号") : MenuText("COPY ADDRESS", "复制连接地址");
            if (networkLanCopyButton != null)
            {
                networkLanCopyButton.IsVisible = dualStackHost;
                networkLanCopyButton.IsEnabled = dualStackHost;
                networkLanCopyButton.Text = Time.unscaledTime < lanCopyFeedbackUntil
                    ? MenuText("LAN COPIED", "已复制 IP ✓") : MenuText("COPY LAN IP", "复制局域网地址");
            }
            if (networkLanSwitchButton != null)
            {
                if (dualStackHost && !foyerLanScanned) ScanFoyerLanAddresses();
                bool showSwitch = dualStackHost && foyerLanAddresses.Count > 1;
                networkLanSwitchButton.IsVisible = showSwitch;
                networkLanSwitchButton.IsEnabled = showSwitch;
                networkLanSwitchButton.Text = MenuText("SWITCH NIC (", "切换网卡 (")
                    + (foyerLanIndex + 1) + "/" + Mathf.Max(1, foyerLanAddresses.Count) + ")";
            }
            if (networkMidRunJoinButton != null)
            {
                bool showMidRun = !IsClient && (hosting || SteamIsHostSide());
                networkMidRunJoinButton.IsVisible = showMidRun;
                networkMidRunJoinButton.IsEnabled = showMidRun && !teamEntryCommitted;
                networkMidRunJoinButton.Text = MenuText("MID-RUN JOIN", "允许中途加入");
            }
            if (networkFriendlyGoopButton != null)
            {
                bool canEditGoop = !IsClient && (hosting || SteamIsHostSide()) && !teamEntryCommitted;
                bool friendlyGoopOn = FoyerLobbyRules.FriendlyGoopDamageAllowed(lobbyRules);
                networkFriendlyGoopButton.IsVisible = true;
                networkFriendlyGoopButton.IsEnabled = canEditGoop;
                networkFriendlyGoopButton.Text = friendlyGoopOn
                    ? MenuText("[x] FRIENDLY GOOP DMG", "[√] 友方火毒伤害")
                    : MenuText("[ ] FRIENDLY GOOP DMG", "[ ] 友方火毒伤害");
            }
            // 状态行每帧跟着名单走（成员进出/假人开关都会改变人数，切页时只刷一次不够）。
            if (networkSteamStatus != null) networkSteamStatus.Text = BoardSubtitle();
            teamRoomNotice.Text = TeamRoomNoticeText();
            teamRoomNotice.IsVisible = teamRoomNotice.Text.Length > 0;
            // 单设备预览：只有配置文件显式打开 Debug.SteamBoardFakeJoin 才响应（默认关）。
            if (cfgDebugFakeJoin != null && cfgDebugFakeJoin.Value)
            {
                if (Input.GetKeyDown(KeyCode.F7))
                    steamBoardFakeCount = Mathf.Min(MaxPeers, steamBoardFakeCount + 1);
                if (Input.GetKeyDown(KeyCode.F8))
                    steamBoardFakeCount = Mathf.Max(0, steamBoardFakeCount - 1);
            }
            else
            {
                steamBoardFakeCount = 0;
            }
            if (networkSteamStartButton != null)
            {
                bool host = hosting && !IsClient;
                networkSteamStartButton.Text = host
                    ? MenuText("START GAME", "开始游戏")
                    : MenuText("WAITING FOR THE HOST TO START", "等待主机开始游戏…");
                networkSteamStartButton.IsEnabled = host && !teamEntryCommitted && LobbyAdmissionsClear();
            }
            networkSteamHostButton.Text = SteamHasLobby
                ? MenuText("INVITE FRIENDS", "邀请好友") : MenuText("SWITCH LAN IP", "切换局域网地址");
            networkSteamHostButton.IsEnabled = SteamHasLobby || foyerLanAddresses.Count > 1;
            networkSteamHostButton.IsVisible = SteamHasLobby || !IsClient;
            networkSteamJoinButton.Text = Time.unscaledTime < teamLeaveConfirmUntil
                ? MenuText("CONFIRM LEAVE", "确认退出")
                : hosting && !IsClient ? MenuText("DISBAND TEAM", "解散队伍") : MenuText("LEAVE TEAM", "离开队伍");
            // 设计 §4.2：可见性二选一在房间内也可见；仅房主、未开局、未倒计时时可改。
            if (networkSteamPublicButton != null)
            {
                networkSteamPublicButton.Text = steamRoomVisibility == SteamRoomVisibility.Public
                    ? MenuText("[x] PUBLIC", "[√] 公开") : MenuText("[ ] PUBLIC", "[ ] 公开");
                networkSteamPublicButton.IsEnabled = SteamVisibilityChangeAvailable()
                    && SelectedSteamBackendKind() == SteamBackendKind.Sockets;
            }
            if (networkSteamFriendsButton != null)
            {
                networkSteamFriendsButton.Text = steamRoomVisibility == SteamRoomVisibility.Friends
                    ? MenuText("[x] FRIENDS ONLY", "[√] 仅好友可见") : MenuText("[ ] FRIENDS ONLY", "[ ] 仅好友可见");
                networkSteamFriendsButton.IsEnabled = SteamVisibilityChangeAvailable();
            }
            UpdateSteamBoardSlots();
        }

        // 大厅的行位：标题(0) → 状态行(47) → 格子条带(104) → 可见性行 → 两行按钮 → 浏览 → 返回 → 高度。
        // 每帧跑：LayoutNativeNetworkMenu 会把所有行宽重设成面板宽，两列按钮要在其后矫正。
        // 用户要求（2026-09-24）：所有行位与尺寸按画面等比缩放，不写死逻辑像素。
        private void LayoutSteamBoard()
        {
            if (networkMenu == null || networkMenuView != NetworkMenuView.Steam
                || !TeamRoomOpen())
                return;
            Vector2 screen = networkMenu.GUIManager == null
                ? new Vector2(PanelDesignWidth, PanelDesignHeight) : networkMenu.GUIManager.GetScreenSize();
            float s = PanelLayoutScale(screen);
            float w = screen.x / s, h = screen.y / s, sceneW = w - 350;
            bool dualStackHost = !IsClient && SteamHasLobby && UsesUdpTransport;
            LobbyPlace(networkSteamPublicButton, 36, 112, 168, 48, s);
            LobbyPlace(networkSteamFriendsButton, 216, 112, 216, 48, s);
            if (networkMidRunJoinButton != null && networkMidRunJoinButton.IsVisible)
            {
                float midX = SteamHasLobby ? 448f : 36f;
                LobbyPlace(networkMidRunJoinButton, midX, 112, 236, 48, s);
                LobbyButtonIcon(networkMidRunJoinButton,
                    allowMidRunJoin ? "browser_check_on" : "browser_check_off", true, false);
            }
            if (dualStackHost && networkLanSwitchButton != null && networkLanSwitchButton.IsVisible)
            {
                LobbyPlace(networkLanSwitchButton, 696, 112, 180, 48, s);
                LobbyButtonIcon(networkLanSwitchButton, "icon_ip", false, false);
            }
            if (dualStackHost && networkLanCopyButton != null)
            {
                LobbyPlace(networkSteamCopyButton, 36, h - 66, 184, 48, s);
                LobbyPlace(networkLanCopyButton, 232, h - 66, 208, 48, s);
                LobbyPlace(networkSteamHostButton, 452, h - 66, 180, 48, s);
                LobbyButtonIcon(networkLanCopyButton, "icon_ip", false, false);
            }
            else
            {
                LobbyPlace(networkSteamCopyButton, 36, h - 66, 190, 48, s);
                LobbyPlace(networkSteamHostButton, 244, h - 66, 250, 48, s);
            }
            if (networkFriendlyGoopButton != null && networkFriendlyGoopButton.IsVisible)
            {
                LobbyPlace(networkFriendlyGoopButton, w - 324, h - 122, 288, 44, s);
                networkFriendlyGoopButton.Text = MenuText("FRIENDLY GOOP DMG", "友方火毒伤害");
                LobbyButtonIcon(networkFriendlyGoopButton,
                    FoyerLobbyRules.FriendlyGoopDamageAllowed(lobbyRules) ? "browser_check_on" : "browser_check_off",
                    true, false);
            }
            LobbyPlace(networkSteamStartButton, w - 324, h - 66, 288, 48, s);
            LobbyPlace(networkSteamJoinButton, w - 366, LobbyTopActionY(LobbyScreenScale(s, screen.y, Screen.height)),
                220, 44, s);
            networkSteamBrowseButton.IsVisible = false;
            LobbyPlace(networkSteamStatus, 36, h - 120, sceneW - 72, 32, s);
            LobbyLabelStyle(networkSteamStatus, 16);
            LobbyPlace(teamRoomNotice, 36, h - 186, sceneW - 72, 60, s);
            LobbyLabelStyle(teamRoomNotice, 16);
            teamRoomNotice.WordWrap = true;
            teamRoomNotice.Color = LobbyCoral;
            LobbyButtonIcon(networkSteamCopyButton, "icon_copy", false, false);
            LobbyButtonIcon(networkSteamHostButton, SteamHasLobby ? "icon_invite" : "icon_ip", false, false);
            LobbyButtonIcon(networkSteamJoinButton, "icon_exit", false, false);
            networkSteamPublicButton.Text = MenuText("PUBLIC", "公开");
            networkSteamFriendsButton.Text = MenuText("FRIENDS ONLY", "仅好友可见");
            LobbyButtonIcon(networkSteamPublicButton,
                steamRoomVisibility == SteamRoomVisibility.Public ? "browser_check_on" : "browser_check_off", true, false);
            LobbyButtonIcon(networkSteamFriendsButton,
                steamRoomVisibility == SteamRoomVisibility.Friends ? "browser_check_on" : "browser_check_off", true, false);
            LobbyPlace(menuGate, sceneW / 2 - 144, 200, 288, 288, s);
            LobbyPlace(menuGateCaption, sceneW / 2 - 184, 490, 368, 38, s);
            LobbyPlace(menuDivider, w - 350, 112, 1, h - 224, s);
            if (networkSteamMembers != null) networkSteamMembers.IsVisible = false;
        }

        // 四格名单：格子与名字按同一比例缩放，任何分辨率下四格都完整落在面板里。
        private void UpdateSteamBoardSlots()
        {
            if (networkMenu == null || steamBoardSlotBg == null) return;
            LobbyBoardEntry[] entries = TeamRoomEntries();
            Vector2 screen = networkMenu.GUIManager == null
                ? new Vector2(PanelDesignWidth, PanelDesignHeight) : networkMenu.GUIManager.GetScreenSize();
            float s = PanelLayoutScale(screen);
            // Fixed native rows are the new room presentation. They do not load the
            // rejected four-card P1/P2/P3/P4 artwork.
            steamBoardUsingFallback = false;
            if (networkSteamMembers != null) networkSteamMembers.IsVisible = false;
            float cellW = 284f * s;
            for (int slot = 0; slot < steamBoardSlotBg.Length; slot++)
            {
                LobbyBoardEntry entry = entries != null && slot < entries.Length
                    ? entries[slot] : default(LobbyBoardEntry);
                dfTextureSprite icon = steamBoardSlotIcon[slot];
                dfLabel name = steamBoardSlotName[slot];
                dfLabel role = steamBoardSlotRole[slot];
                float x = screen.x - 320f * s;
                float y = (144f + slot * 104f) * s;
                // 卡片 = SurfaceRaised 底 + 1 像素 Border 描边；本机玩家的卡描边换成黄铜，空位用更暗的 Surface。
                LobbyFrame card = steamBoardCards != null && slot < steamBoardCards.Length ? steamBoardCards[slot] : null;
                if (card != null)
                {
                    LobbyShowFrame(card, true);
                    LobbyPlaceFrame(card, x / s, y / s, 284f, 88f, s);
                    LobbyFrameColors(card, entry.Present && entry.Self ? UiTheme.Brass : UiTheme.Border,
                        entry.Present ? UiTheme.SurfaceRaised : UiTheme.Surface);
                }
                // 顶上一条槽位色（空位是暗线；重连保留的席位压暗，与结算页的离线卡同做法）。
                dfTextureSprite strip = steamBoardSlotStrip != null ? steamBoardSlotStrip[slot] : null;
                if (strip != null)
                {
                    float unit = LobbyLine(s);
                    strip.IsVisible = true;
                    strip.RelativePosition = new Vector3(x + 4f * unit, y + 4f * unit, 0f);
                    strip.Size = new Vector2(cellW - 8f * unit, 4f * unit);
                    strip.Color = entry.Present ? UiTheme.WithAlpha(SlotColor(slot), entry.Reconnecting ? 0.4f : 1f)
                        : (Color)UiTheme.Line;
                }
                // 「重连中」天蓝小标签（右上角）；出现时名字标签让出它的位置。
                bool chip = entry.Present && entry.Reconnecting;
                dfTextureSprite chipBg = steamBoardChipBg != null ? steamBoardChipBg[slot] : null;
                dfLabel chipText = steamBoardChipText != null ? steamBoardChipText[slot] : null;
                if (chipBg != null && chipText != null)
                {
                    chipBg.IsVisible = chipText.IsVisible = chip;
                    if (chip)
                    {
                        chipBg.RelativePosition = new Vector3(x + (284f - 8f - 64f) * s, y + 14f * s, 0f);
                        chipBg.Size = new Vector2(64f * s, 22f * s);
                        chipText.RelativePosition = chipBg.RelativePosition;
                        chipText.Size = chipBg.Size;
                        LobbyLabelStyle(chipText, 14);
                        chipText.Color = UiTheme.Backdrop;
                        chipText.Text = MenuText("REJOIN", "重连中");
                    }
                }
                if (name != null)
                {
                    name.IsVisible = true;
                    name.RelativePosition = new Vector3(x + 42f * s, y + 12f * s, 0f);
                    name.Size = new Vector2(cellW - (chip ? 126f : 54f) * s, 32f * s);
                    name.TextAlignment = TextAlignment.Left;
                    LobbyLabelStyle(name, 18);
                    string label = entry.Present
                        ? SteamRoster.FitDisplayWidth(entry.Name, 24)
                        : MenuText("WAITING FOR PLAYER", "等待玩家加入");
                    name.Text = FitLobbyLabel(name, label);
                    name.Color = !entry.Present || entry.Reconnecting ? LobbyMuted
                        : entry.Self ? LobbyGreen : LobbyInk;
                }
                role.IsVisible = true;
                role.RelativePosition = new Vector3(x + 42f * s, y + 48f * s, 0f);
                role.Size = new Vector2(cellW - 54f * s, 24f * s);
                LobbyLabelStyle(role, 14);
                role.Color = LobbyMuted;
                string originTag = !entry.Present || entry.Host ? ""
                    : entry.Origin == PeerTransportOrigin.Lan ? MenuText(" · LAN", " · 局域网")
                    : entry.Origin == PeerTransportOrigin.Steam ? " · Steam" : "";
                role.Text = !entry.Present ? MenuText("OPEN SEAT", "开放席位") : (entry.Host ? MenuText("HOST", "房主") : MenuText("PLAYER", "队员"))
                    + (entry.Self ? MenuText(" · YOU", " · 你") : "") + originTag
                    + (entry.Reconnecting ? MenuText(" · RECONNECTING", " · 重连中") : "");
                if (icon != null)
                {
                    icon.IsVisible = true;
                    icon.RelativePosition = new Vector3(x + 8f * s, y + 20f * s, 0f);
                    icon.Size = new Vector2(20f * s, 20f * s);
                    string iconKey = !entry.Present ? "icon_wait"
                        : entry.Host ? "icon_host"
                        : entry.Origin == PeerTransportOrigin.Lan ? "icon_ip"
                        : entry.Origin == PeerTransportOrigin.Steam ? "icon_steam"
                        : SteamHasLobby ? "icon_steam" : "icon_ip";
                    Texture2D sprite = LobbySprite(iconKey, false);
                    icon.Texture = sprite != null ? sprite : Texture2D.whiteTexture;
                    icon.Color = sprite != null ? Color.white : (Color)UiTheme.Brass;
                }
            }
        }

        private string SteamBoardFallbackText(LobbyBoardEntry[] entries)
        {
            StringBuilder sb = new StringBuilder();
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                LobbyBoardEntry entry = entries != null && slot < entries.Length
                    ? entries[slot] : default(LobbyBoardEntry);
                if (slot > 0) sb.Append('\n');
                sb.Append(MenuText("SLOT ", "座位 ")).Append(slot + 1).Append("  ");
                if (!entry.Present)
                {
                    sb.Append(MenuText("WAITING FOR PLAYERS...", "等待玩家加入…"));
                    continue;
                }
                sb.Append(entry.Name);
                if (entry.Host) sb.Append(MenuText(" [host]", "（房主）"));
                if (entry.Self) sb.Append(MenuText("", "（你）"));
                if (entry.Reconnecting) sb.Append(MenuText(" (reconnecting)", "（重连中）"));
            }
            return sb.ToString();
        }

        // 状态行：显示双通道连接信息、人数与中途加入状态。
        private string BoardSubtitle()
        {
            LobbyBoardEntry[] entries = TeamRoomEntries();
            int present = 0;
            if (entries != null)
                for (int i = 0; i < entries.Length; i++)
                    if (entries[i].Present) present++;
            ScanFoyerLanAddresses();
            string lanText = (foyerLanAddresses.Count > 0 ? foyerLanAddresses[foyerLanIndex] : "--") + ":" + boundPort;
            string head;
            if (SteamHasLobby && !IsClient && UsesUdpTransport)
                head = MenuText("Steam+LAN · Room ", "Steam+局域网 · 房间 ") + steamLobby.CurrentLobbyId + " · " + lanText;
            else if (SteamHasLobby)
                head = MenuText("ROOM ", "房间 ") + steamLobby.CurrentLobbyId;
            else if (IsClient)
                head = MenuText("HOST ", "主机 ") + ipField;
            else
                head = MenuText("LAN ", "局域网 ") + lanText;
            string midTag = !IsClient ? (allowMidRunJoin
                ? MenuText(" · Mid-Run:ON", " · 中途加入:开")
                : MenuText(" · Mid-Run:OFF", " · 中途加入:关")) : "";
            return head + "  " + present + "/" + (MaxPeers + 1) + midTag;
        }
    }
}
