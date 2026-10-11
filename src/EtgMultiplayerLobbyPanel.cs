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
        private dfLabel teamRoomNotice;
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
            steamBoardSlotBg = new dfTextureSprite[SteamLobbySession.Capacity];
            steamBoardSlotIcon = new dfTextureSprite[SteamLobbySession.Capacity];
            steamBoardSlotName = new dfLabel[SteamLobbySession.Capacity];
            steamBoardSlotRole = new dfLabel[SteamLobbySession.Capacity];
            for (int slot = 0; slot < SteamLobbySession.Capacity; slot++)
            {
                // 占用格的“盖字底”：素材格子里本来就印着“等待玩家加入...”原字，
                // 有人进来时要先用底色盖掉再叠名字（IMGUI 版同款 SlotBgColor）。
                dfTextureSprite bg = networkMenu.AddControl<dfTextureSprite>();
                bg.name = "EtgmBoardSlotBg" + slot;
                bg.Texture = Texture2D.whiteTexture;
                bg.Color = UiSkin.SlotBgColor;
                bg.IsInteractive = false;
                bg.CanFocus = false;
                bg.IsVisible = false;
                steamBoardSlotBg[slot] = bg;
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

        private void HideSteamBoardControls()
        {
            if (teamRoomNotice != null) teamRoomNotice.IsVisible = false;
            steamBoardUsingFallback = false;
            if (steamBoardSlotBg != null)
                for (int slot = 0; slot < steamBoardSlotBg.Length; slot++)
                    if (steamBoardSlotBg[slot] != null) steamBoardSlotBg[slot].IsVisible = false;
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
            if (networkSteamCopyButton != null)
                networkSteamCopyButton.Text = Time.unscaledTime < steamBoardCopyFeedbackUntil
                    ? MenuText("COPIED", "已复制 ✓")
                    : SteamHasLobby ? MenuText("COPY ROOM ID", "复制房间号") : "复制连接地址";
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
            networkSteamHostButton.Text = SteamHasLobby ? "邀请好友" : "切换局域网地址";
            networkSteamHostButton.IsEnabled = SteamHasLobby || foyerLanAddresses.Count > 1;
            networkSteamHostButton.IsVisible = SteamHasLobby || !IsClient;
            networkSteamJoinButton.Text = Time.unscaledTime < teamLeaveConfirmUntil ? "确认退出"
                : hosting && !IsClient ? "解散队伍" : "离开队伍";
            // 设计 §4.2：可见性二选一在房间内也可见；仅房主、未开局、未倒计时时可改。
            if (networkSteamPublicButton != null)
            {
                networkSteamPublicButton.Text = steamRoomVisibility == SteamRoomVisibility.Public
                    ? MenuText("[x] PUBLIC", "[√] 公开") : MenuText("[ ] PUBLIC", "[ ] 公开");
                networkSteamPublicButton.IsEnabled = SteamVisibilityChangeAvailable();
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
            LobbyPlace(networkSteamPublicButton, 36, 112, 180, 48, s);
            LobbyPlace(networkSteamFriendsButton, 228, 112, 228, 48, s);
            LobbyPlace(networkSteamCopyButton, 36, h - 66, 190, 48, s);
            LobbyPlace(networkSteamHostButton, 244, h - 66, 250, 48, s);
            LobbyPlace(networkSteamStartButton, w - 324, h - 66, 288, 48, s);
            LobbyPlace(networkSteamJoinButton, w - 366, 22, 220, 44, s);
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
            networkSteamPublicButton.Text = "公开";
            networkSteamFriendsButton.Text = "仅好友可见";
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
            float cellH = 88f * s;
            for (int slot = 0; slot < steamBoardSlotBg.Length; slot++)
            {
                LobbyBoardEntry entry = entries != null && slot < entries.Length
                    ? entries[slot] : default(LobbyBoardEntry);
                dfTextureSprite bg = steamBoardSlotBg[slot];
                dfTextureSprite icon = steamBoardSlotIcon[slot];
                dfLabel name = steamBoardSlotName[slot];
                dfLabel role = steamBoardSlotRole[slot];
                float x = screen.x - 320f * s;
                float y = (144f + slot * 104f) * s;
                if (bg != null)
                {
                    bg.IsVisible = true;
                    bg.RelativePosition = new Vector3(x, y, 0f);
                    bg.Size = new Vector2(cellW, cellH);
                    bg.Color = new Color32(34, 48, 39, 255);
                }
                if (name != null)
                {
                    name.IsVisible = true;
                    name.RelativePosition = new Vector3(x + 42f * s, y + 12f * s, 0f);
                    name.Size = new Vector2(cellW - 54f * s, 32f * s);
                    name.TextAlignment = TextAlignment.Left;
                    LobbyLabelStyle(name, 18);
                    string label = entry.Present
                        ? SteamRoster.FitDisplayWidth(entry.Name, 24)
                        : MenuText("WAITING FOR PLAYER", "等待玩家加入");
                    name.Text = FitLobbyLabel(name, label);
                    name.Color = entry.Reconnecting ? new Color(0.7f, 0.7f, 0.72f, 1f)
                        : (Color)(entry.Self ? LobbyGreen : LobbyInk);
                }
                role.IsVisible = true;
                role.RelativePosition = new Vector3(x + 42f * s, y + 48f * s, 0f);
                role.Size = new Vector2(cellW - 54f * s, 24f * s);
                LobbyLabelStyle(role, 13);
                role.Color = LobbyMuted;
                role.Text = !entry.Present ? "开放席位" : (entry.Host ? "房主" : "队员")
                    + (entry.Self ? " · 你" : "") + (entry.Reconnecting ? " · 重连中" : "");
                if (icon != null)
                {
                    icon.IsVisible = true;
                    icon.RelativePosition = new Vector3(x + 8f * s, y + 20f * s, 0f);
                    icon.Size = new Vector2(20f * s, 20f * s);
                    Texture2D sprite = LobbySprite(!entry.Present ? "icon_wait"
                        : entry.Host ? "icon_host" : SteamHasLobby ? "icon_steam" : "icon_ip", false);
                    icon.Texture = sprite != null ? sprite : Texture2D.whiteTexture;
                    icon.Color = sprite != null ? Color.white : UiSkin.GoldColor;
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

        // 状态行“房间 <id>  n/4”：人数从同一份名单数据数出来（含假人预览）。
        private string BoardSubtitle()
        {
            LobbyBoardEntry[] entries = TeamRoomEntries();
            int present = 0;
            if (entries != null)
                for (int i = 0; i < entries.Length; i++)
                    if (entries[i].Present) present++;
            ScanFoyerLanAddresses();
            return (SteamHasLobby ? MenuText("ROOM ", "房间 ") + steamLobby.CurrentLobbyId
                : IsClient ? "主机 " + ipField : "局域网 "
                    + (foyerLanAddresses.Count > 0 ? foyerLanAddresses[foyerLanIndex] : "--") + ":" + boundPort)
                + "  " + present + "/" + (MaxPeers + 1);
        }
    }
}
