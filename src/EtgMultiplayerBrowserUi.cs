using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private NetworkAddressTextbox browserSearch;
        private dfButton browserJoin, browserPrevious, browserNext, browserJoinable, browserCompatible, browserDistance;
        private dfLabel browserDetails;
        private dfTextureSprite[] browserIcons;
        private dfTextureSprite browserSearchIcon, browserStateIcon;
        private readonly List<SteamRoomListing> browserFiltered = new List<SteamRoomListing>();
        private string browserSelectedId = "";
        private int browserPage;
        private const int BrowserRowsPerPage = 5;
        private dfLabel[] browserColumnTitles;
        private dfLabel[,] browserCells;
        private dfLabel browserDetailTitle, browserPageLabel, browserEmptyLabel;
        private dfTextureSprite browserSelection;
        private dfTextureSprite[] browserRowLines;
        // 设计 §5.2：房名搜索是本地 300 ms 防抖搜索；过滤/排序只在输入落定或目录结果变化时重算，
        // 不在每帧重建整张表。
        private string browserSearchTerm = "";
        private string browserSearchApplied = "";
        private float browserSearchDueAt = -1f;
        private bool browserFilterDirty = true;
        private uint browserFilterRevision = uint.MaxValue;

        private void EnsureBrowserControls()
        {
            if (networkMenu == null || browserSearch != null) return;
            browserSearch = networkMenu.AddControl<NetworkAddressTextbox>();
            browserSearch.name = "EtgmBrowserSearch";
            browserSearch.Font = networkMainMenu.NewGameButton.Font;
            browserSearch.Atlas = networkAddressInput.Atlas;
            browserSearch.BackgroundSprite = browserSearch.SelectionSprite = "input-fill";
            browserSearch.TextScale = networkMainMenu.NewGameButton.TextScale * 0.65f;
            LobbyInputStyle(browserSearch);
            browserSearch.Padding = new RectOffset(40, 12, 6, 4);
            browserSearch.Pivot = dfPivotPoint.TopLeft;
            browserSearch.Size = new Vector2(networkMenu.Width, 34f);
            browserSearch.MaxLength = 48;
            browserSearch.Text = "";
            browserSearch.SelectOnFocus = true;
            browserSearch.CanFocus = browserSearch.IsInteractive = true;
            browserSearch.IsVisible = false;
            browserSearchIcon = networkMenu.AddControl<dfTextureSprite>();
            browserSearchIcon.name = "EtgmBrowserSearchIcon";
            browserSearchIcon.Texture = LobbySprite("browser_search", true);
            browserSearchIcon.IsInteractive = false;
            browserSearchIcon.Size = new Vector2(16f, 16f);
            browserStateIcon = networkMenu.AddControl<dfTextureSprite>();
            browserStateIcon.name = "EtgmBrowserStateIcon";
            browserStateIcon.IsInteractive = false;
            browserStateIcon.Size = new Vector2(24f, 24f);
            browserJoinable = CreateNetworkMenuButton("EtgmBrowserJoinable", 0f, delegate
            {
                directoryOnlyJoinable = !directoryOnlyJoinable;
                browserPage = 0;
                browserFilterDirty = true;
                RequestSteamDirectory(true);
            });
            browserCompatible = CreateNetworkMenuButton("EtgmBrowserCompatible", 0f, delegate
            {
                directoryOnlyCompatible = !directoryOnlyCompatible;
                browserPage = 0;
                browserFilterDirty = true;
                RequestSteamDirectory(true);
            });
            browserDistance = CreateNetworkMenuButton("EtgmBrowserDistance", 0f, delegate
            {
                directoryNearby = !directoryNearby;
                browserPage = 0;
                browserFilterDirty = true;
                RequestSteamDirectory(true);
            });
            browserPrevious = CreateNetworkMenuButton("EtgmBrowserPrevious", 0f,
                delegate { if (browserPage > 0) browserPage--; });
            browserNext = CreateNetworkMenuButton("EtgmBrowserNext", 0f,
                delegate { if ((browserPage + 1) * BrowserRowsPerPage < browserFiltered.Count) browserPage++; });
            browserJoin = CreateNetworkMenuButton("EtgmBrowserJoin", 0f,
                delegate
                {
                    SteamRoomListing selected = SelectedBrowserRoom();
                    if (selected != null && selected.Joinable) JoinDirectoryRoom(selected.Id);
                });
            browserDetails = CreateNetworkMenuLabel("EtgmBrowserDetails", 352f, 40f);
            browserDetails.ProcessMarkup = false;
            browserIcons = new dfTextureSprite[networkSteamRoomRows.Length];
            for (int i = 0; i < browserIcons.Length; i++)
            {
                browserIcons[i] = networkMenu.AddControl<dfTextureSprite>();
                browserIcons[i].name = "EtgmBrowserRoomIcon" + i;
                browserIcons[i].IsInteractive = false;
                browserIcons[i].CanFocus = false;
                browserIcons[i].Size = new Vector2(16f, 16f);
                browserIcons[i].IsVisible = false;
                networkSteamRoomRows[i].Padding = new RectOffset(30, 8, 0, 0);
            }
            browserColumnTitles = new dfLabel[5];
            string[] headings = { "ROOM", "PLAYERS", "PING", "VERSION", "STATUS" };
            string[] headingsZh = { "房间", "人数", "预测延迟", "版本", "状态" };
            for (int i = 0; i < headings.Length; i++)
            {
                browserColumnTitles[i] = CreateNetworkMenuLabel("EtgmBrowserColumn" + i, 0, 24);
                browserColumnTitles[i].Text = MenuText(headings[i], headingsZh[i]);
            }
            browserCells = new dfLabel[BrowserRowsPerPage, 6];
            for (int row = 0; row < BrowserRowsPerPage; row++)
                for (int col = 0; col < 6; col++)
                    browserCells[row, col] = CreateNetworkMenuLabel("EtgmBrowserCell" + row + "_" + col, 0, 24);
            browserDetailTitle = CreateNetworkMenuLabel("EtgmBrowserDetailTitle", 0, 32);
            browserDetailTitle.Text = MenuText("ROOM DETAILS", "房间详情");
            browserPageLabel = CreateNetworkMenuLabel("EtgmBrowserPage", 0, 24);
            browserEmptyLabel = CreateNetworkMenuLabel("EtgmBrowserEmpty", 0, 60);
            browserEmptyLabel.TextAlignment = TextAlignment.Center;
            // 选中行左侧 3 像素黄铜竖条（行底色另按状态着色，见 UpdateBrowser）。
            browserSelection = LobbyImage(networkMenu, "EtgmDecorSelection", Texture2D.whiteTexture, UiTheme.Brass);
            browserRowLines = new dfTextureSprite[BrowserRowsPerPage];
            for (int i = 0; i < BrowserRowsPerPage; i++)
                browserRowLines[i] = LobbyImage(networkMenu, "EtgmDecorRowLine" + i, Texture2D.whiteTexture,
                    UiTheme.Line);
            SetBrowserControlsVisible(false);
        }

        private void SetBrowserControlsVisible(bool visible)
        {
            foreach (dfControl control in new dfControl[] { browserSearch, browserJoinable, browserCompatible,
                browserDistance, browserPrevious, browserNext, browserJoin, browserDetails,
                browserSearchIcon, browserStateIcon })
                if (control != null) control.IsVisible = visible;
            if (browserColumnTitles != null)
                foreach (dfLabel label in browserColumnTitles) label.IsVisible = visible;
            if (browserCells != null)
                foreach (dfLabel label in browserCells) label.IsVisible = visible;
            foreach (dfControl c in new dfControl[] { browserDetailTitle, browserPageLabel, browserEmptyLabel, browserSelection })
                if (c != null) c.IsVisible = visible;
            if (browserRowLines != null)
                foreach (dfTextureSprite line in browserRowLines) line.IsVisible = visible;
            if (!visible && browserIcons != null)
                foreach (dfTextureSprite icon in browserIcons) icon.IsVisible = false;
        }

        private SteamRoomListing SelectedBrowserRoom()
        {
            foreach (SteamRoomListing room in browserFiltered)
                if (room.Id == browserSelectedId) return room;
            return null;
        }

        private void LayoutBrowser()
        {
            if (networkMenuView != NetworkMenuView.SteamBrowser || browserSearch == null) return;
            Vector2 screen = networkMenu.GUIManager == null
                ? new Vector2(PanelDesignWidth, PanelDesignHeight) : networkMenu.GUIManager.GetScreenSize();
            float s = PanelLayoutScale(screen);
            float width = screen.x / s, height = screen.y / s, listWidth = width - 406;
            LobbyPlace(networkSteamStatus, 36, 216, width - 72, 28, s);
            LobbyLabelStyle(networkSteamStatus, 14);
            networkSteamStatus.Color = LobbyMuted;
            LobbyPlace(browserSearch, 36, 168, width - 830, 44, s);
            browserSearch.TextScale = LobbyTextScale(18f, browserSearch.Font.FontSize, LobbyPixelsPerUnit(browserSearch));
            LobbySyncRing(menuSearchRing, browserSearch, s);
            LobbyPlace(browserSearchIcon, 48, 178, 24, 24, s);
            LobbyPlace(browserJoinable, width - 770, 168, 158, 44, s);
            LobbyPlace(browserCompatible, width - 602, 168, 166, 44, s);
            LobbyPlace(browserDistance, width - 422, 168, 218, 44, s);
            LobbyPlace(networkSteamBrowseButton, width - 188, 168, 152, 44, s);
            // 房间列表与右侧详情各一块带框面板（外框 1 像素 Border + 四角铆钉）；列表框把表头与五行框在里面，
            // 翻页按钮留在框下沿之外。
            LobbyPlaceFrame(menuListFrame, 32, 244, width - 398, 362, s);
            LobbyPlaceFrame(menuDetailFrame, width - 350, 244, 314, 362, s);
            LobbyPlaceRaw(menuHeaderRule, 36f * s, 280f * s, listWidth * s, LobbyLine(s));
            float[] fractions = { 0.05f, 0.48f, 0.60f, 0.73f, 0.86f };
            for (int col = 0; col < 5; col++)
            {
                LobbyPlace(browserColumnTitles[col], 36 + listWidth * fractions[col], 252,
                    col == 0 ? listWidth * 0.4f : listWidth * 0.13f, 26, s);
                LobbyLabelStyle(browserColumnTitles[col], 14);
                browserColumnTitles[col].Color = LobbyMuted;
            }
            for (int i = 0; i < networkSteamRoomRows.Length; i++)
            {
                float y = 286 + 64 * i;
                LobbyPlace(networkSteamRoomRows[i], 36, y, listWidth, 62, s);
                LobbyPlace(browserRowLines[i], 36, y + 63, listWidth, 1, s);
                LobbyPlace(browserIcons[i], 46, y + 20, 20, 20, s);
                for (int col = 0; col < 6; col++)
                {
                    float x = 36 + listWidth * fractions[col < 2 ? 0 : col - 1];
                    LobbyPlace(browserCells[i, col], x, y + (col == 0 ? 6 : col == 1 ? 34 : 20),
                        col < 2 ? listWidth * 0.41f : listWidth * 0.13f - 4, col == 1 ? 22 : 28, s);
                    // 单元格颜色由 UpdateBrowser 按行数据着色；这里只排版，不能再把颜色冲回默认。
                    LobbyLabelMetrics(browserCells[i, col], col == 0 ? 20 : col == 1 ? 14 : 16);
                }
            }
            LobbyPlace(browserStateIcon, 36 + listWidth / 2 - 48, 354, 96, 96, s);
            bool repair = steamAvailabilityReason == SteamGameBridge.InstallFailure;
            LobbyPlace(browserEmptyLabel, 76, repair ? 326 : 466, listWidth - 80, repair ? 230 : 66, s);
            LobbyLabelStyle(browserEmptyLabel, repair ? 18 : 20);
            browserEmptyLabel.WordWrap = repair;
            browserEmptyLabel.Color = !string.IsNullOrEmpty(directoryError) ? LobbyCoral : LobbyMuted;
            LobbyPlace(browserDetailTitle, width - 332, 264, 278, 32, s);
            LobbyHeading(browserDetailTitle, 22);
            LobbyPlace(menuGate, width - 241, 306, 96, 96, s);
            LobbyPlace(browserDetails, width - 332, 420, 278, height - 514, s);
            LobbyLabelStyle(browserDetails, 18);
            browserDetails.WordWrap = true;
            LobbyPlace(browserPageLabel, 36, height - 106, 520, 22, s);
            LobbyLabelStyle(browserPageLabel, 14);
            browserPageLabel.Color = LobbyMuted;
            LobbyPlace(browserPrevious, width - 470, height - 112, 48, 26, s);
            LobbyPlace(browserNext, width - 414, height - 112, 48, 26, s);
            LobbyPlace(browserJoin, width - 324, height - 66, 288, 48, s);
            LobbyPlace(networkSteamCreateButton, width - 366,
                LobbyTopActionY(LobbyScreenScale(s, screen.y, Screen.height)), 220, 44, s);
        }

        private bool BrowserFilterDue()
        {
            if (browserFilterDirty || browserFilterRevision != directoryRevision) return true;
            return browserSearchApplied != browserSearchTerm
                && browserSearchDueAt >= 0f && Time.unscaledTime >= browserSearchDueAt;
        }

        // 设计 §5.2：搜索是本地 300 ms 防抖搜索，过滤/排序结果只在输入落定或目录结果更新后重算。
        private void RefreshBrowserFilter()
        {
            string term = SteamRoomText.Clean(browserSearch == null ? "" : browserSearch.Text, 48);
            if (term != browserSearchTerm)
            {
                browserSearchTerm = term;
                browserSearchDueAt = Time.unscaledTime + 0.3f;
            }
            if (!BrowserFilterDue()) return;
            browserFiltered.Clear();
            foreach (SteamRoomListing room in directoryRooms)
                if ((term.Length == 0 || room.Name.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                    && (!directoryOnlyJoinable || room.Joinable)
                    && (!directoryOnlyCompatible || room.Compatible))
                    browserFiltered.Add(room);
            browserSearchApplied = term;
            browserSearchDueAt = -1f;
            browserFilterDirty = false;
            browserFilterRevision = directoryRevision;
            browserPage = Mathf.Clamp(browserPage, 0,
                Math.Max(0, (browserFiltered.Count - 1) / BrowserRowsPerPage));
        }

        private string BrowserDifficultyText(SteamRoomListing room)
        {
            return string.IsNullOrEmpty(room.DifficultyCode) ? MenuText("Unknown", "未知")
                : FormatDifficultyPresetLabel((byte)(room.DifficultyCode[0] - '0'));
        }

        private static string BrowserModeText(SteamRoomListing room)
        {
            if (room == null || string.IsNullOrEmpty(room.Mode)) return "";
            return room.Mode == "standard"
                ? MenuText("STD", "标准")
                : SteamRoster.FitDisplayWidth(room.Mode, 8);
        }

        private string BrowserRefreshNote()
        {
            if (directoryCompletedAt < 0f || directoryCompletedClock.Length == 0) return "";
            return MenuText("  refreshed ", "  上次刷新 ") + directoryCompletedClock
                + (directoryStale ? MenuText(" (may be out of date)", "（可能已过期）") : "");
        }

        private void UpdateBrowser()
        {
            if (browserSearch == null) return;
            LayoutBrowser();
            RefreshBrowserFilter();
            bool english = !UiLanguageIsChinese();
            bool repair = steamAvailabilityReason == SteamGameBridge.InstallFailure;
            browserColumnTitles[0].Text = MenuText("ROOM", "房间");
            browserColumnTitles[1].Text = MenuText("PLAYERS", "人数");
            browserColumnTitles[2].Text = english ? "Predicted ping" : "预测延迟";
            browserColumnTitles[3].Text = MenuText("VERSION", "版本");
            browserColumnTitles[4].Text = MenuText("STATUS", "状态");
            browserDetailTitle.Text = MenuText("ROOM DETAILS", "房间详情");
            browserJoinable.Text = MenuText("JOINABLE ONLY", "仅可加入");
            browserCompatible.Text = MenuText("COMPATIBLE", "仅兼容版本");
            browserDistance.Text = directoryNearby
                ? MenuText("SCOPE: NEARBY", "范围：附近")
                : MenuText("SCOPE: WORLDWIDE", "范围：全球");
            networkSteamPublicButton.Text = MenuText("PUBLIC ROOMS", "公开房间");
            networkSteamFriendsButton.Text = MenuText("FRIENDS ROOMS", "好友房间");
            browserSelection.IsVisible = false;
            for (int i = 0; i < networkSteamRoomRows.Length; i++)
            {
                int index = browserPage * BrowserRowsPerPage + i;
                dfButton row = networkSteamRoomRows[i];
                bool visible = !repair && i < BrowserRowsPerPage && index < browserFiltered.Count;
                row.IsVisible = visible;
                browserIcons[i].IsVisible = visible;
                // 最后一行的分隔线正好落在列表框下沿，让框线自己收尾。
                browserRowLines[i].IsVisible = visible && i < BrowserRowsPerPage - 1;
                for (int col = 0; col < 6; col++) browserCells[i, col].IsVisible = visible;
                if (!visible) continue;
                SteamRoomListing room = browserFiltered[index];
                row.IsEnabled = true; // Disabled rooms can still be inspected.
                row.Text = "";
                // 行底色：默认 Surface、悬停 SurfaceHover（见 LobbyButtonKind.Row）、选中 SurfaceRaised + 黄铜竖条；
                // 进不去的房间（满员 / 版本不符）用 Disabled 底，仍可点开看详情。
                row.NormalBackgroundColor = !room.Joinable ? UiTheme.Disabled
                    : room.Id == browserSelectedId ? UiTheme.SurfaceRaised : UiTheme.Surface;
                browserCells[i, 0].Text = FitLobbyLabel(browserCells[i, 0], room.Name);
                browserCells[i, 1].Text = FitLobbyLabel(browserCells[i, 1],
                    BrowserDifficultyText(room) + MenuText(" · Host: ", " · 房主：") + room.Host);
                browserCells[i, 2].Text = room.Members + " / " + room.Capacity;
                browserCells[i, 3].Text = room.PingText(english);
                browserCells[i, 4].Text = room.Compatible ? (english ? "Match" : "一致") : (english ? "Mismatch" : "不兼容");
                browserCells[i, 5].Text = room.Joinable ? MenuText("Waiting", "等待中")
                    : room.Members >= room.Capacity ? MenuText("Full", "已满员") : MenuText("Closed", "不可加入");
                // 房名奶白、副行 Muted；「一致 / 等待中」是成功态用薄荷绿，「不兼容」是失败态用绯红。
                browserCells[i, 0].Color = room.Joinable ? LobbyInk : LobbyMuted;
                browserCells[i, 1].Color = LobbyMuted;
                browserCells[i, 2].Color = room.Compatible ? LobbyInk : LobbyMuted;
                browserCells[i, 3].Color = room.Compatible ? LobbyInk : LobbyMuted;
                browserCells[i, 4].Color = room.Compatible ? LobbyMint : LobbyCoral;
                browserCells[i, 5].Color = room.Joinable ? LobbyMint : LobbyMuted;
                if (room.Id == browserSelectedId)
                {
                    browserSelection.IsVisible = true;
                    browserSelection.RelativePosition = row.RelativePosition;
                    browserSelection.Size = new Vector2(3 * PanelLayoutScale(networkMenu.Size), row.Height);
                }
                Texture2D icon = LobbySprite(room.Joinable
                    ? directoryFriends ? "browser_friends" : "browser_public"
                    : room.Compatible ? "browser_full" : "browser_version", true);
                browserIcons[i].Texture = icon != null ? icon : Texture2D.whiteTexture;
                browserIcons[i].Color = icon != null ? Color.white : (Color)UiTheme.Faint;
            }
            SteamRoomListing selected = SelectedBrowserRoom();
            int busyFrame = directoryBusy ? (((int)(Time.unscaledTime * 8f)) & 3) : 0;
            Texture2D state = LobbySprite(selected != null
                ? (selected.Joinable ? "browser_join" : "browser_full")
                : directoryBusy ? "browser_busy_" + busyFrame
                : !string.IsNullOrEmpty(directoryError) ? "browser_stamp_error" : "browser_stamp_empty", true);
            browserStateIcon.Texture = state != null ? state : Texture2D.whiteTexture;
            browserStateIcon.Color = state != null ? Color.white : (Color)UiTheme.Faint;
            browserStateIcon.IsVisible = browserFiltered.Count == 0 && !repair;
            browserEmptyLabel.IsVisible = repair || browserFiltered.Count == 0;
            browserEmptyLabel.Text = repair ? SteamAvailabilityDetail()
                : directoryBusy ? MenuText("Searching rooms...", "正在查询房间...")
                : !string.IsNullOrEmpty(directoryError) ? MenuText("Room search failed", "房间查询失败")
                : MenuText("No matching rooms found", "暂无符合条件的房间");
            browserDetails.Text = selected == null ? MenuText("No room selected", "未选择房间")
                : FitLobbyLabel(browserDetails, selected.Name) + "\n"
                    + MenuText("Difficulty  ", "难度  ") + BrowserDifficultyText(selected) + "\n"
                    + MenuText("Host     ", "房主  ") + SteamRoster.FitDisplayWidth(selected.Host, 18) + "\n"
                    + MenuText("Players  ", "人数  ") + selected.Members + " / " + selected.Capacity + "\n"
                    + MenuText("Mode     ", "模式  ") + BrowserModeText(selected) + "\n"
                    + (english ? "Predicted ping: " : "预测延迟：") + selected.PingText(english) + "\n"
                    + selected.VersionText(english, ActiveSteamTransportCapability, RecoveryFormat);
            bool validating = directoryJoinTarget.Length > 0;
            browserJoin.IsEnabled = !repair && selected != null && selected.Joinable && !directoryBusy && !validating;
            browserJoin.Text = validating ? MenuText("VERIFYING...", "验证房间...") : MenuText("JOIN SELECTED", "加入房间");
            browserPrevious.Text = "<";
            browserNext.Text = ">";
            browserPrevious.IsEnabled = browserPage > 0;
            browserNext.IsEnabled = (browserPage + 1) * BrowserRowsPerPage < browserFiltered.Count;
            browserPageLabel.Text = browserFiltered.Count == 0 ? "0 / 0"
                : (browserPage * BrowserRowsPerPage + 1) + " - "
                    + Math.Min((browserPage + 1) * BrowserRowsPerPage, browserFiltered.Count)
                    + " / " + browserFiltered.Count;
            string note = BrowserRefreshNote();
            networkSteamStatus.Text = repair ? (english ? "Steam Sockets unavailable" : "Steam Sockets 不可用")
                : (directoryBusy ? MenuText("SEARCHING ROOMS...", "正在查询房间…")
                : !string.IsNullOrEmpty(directoryError) ? directoryError
                : browserFiltered.Count == 0 ? MenuText("NO ROOMS MATCH.", "没有符合条件的房间。")
                : browserFiltered.Count + MenuText(" RESULTS IN THIS SEARCH", " 条本次查询结果")) + note;
            LobbyButtonIcon(browserJoinable, directoryOnlyJoinable ? "browser_check_on" : "browser_check_off", true, false);
            LobbyButtonIcon(browserCompatible, directoryOnlyCompatible ? "browser_check_on" : "browser_check_off", true, false);
            LobbyButtonIcon(networkSteamBrowseButton, "browser_refresh", true, false);
            LobbyButtonIcon(browserJoin, "browser_join", true, false);
            LobbyButtonIcon(networkSteamCreateButton, "browser_create", true, false);
            LobbyButtonIcon(menuRoomIdButton, "browser_join", true, false);
            LobbyQuietButton(browserJoinable);
            LobbyQuietButton(browserCompatible);
            LobbyQuietButton(networkSteamBrowseButton);
        }

        private void SelectBrowserRow(int visibleIndex)
        {
            int index = browserPage * BrowserRowsPerPage + visibleIndex;
            if (index >= 0 && index < browserFiltered.Count) browserSelectedId = browserFiltered[index].Id;
        }

        private void ClearBrowserPresentation()
        {
            browserColumnTitles = null;
            browserCells = null;
            browserDetailTitle = browserPageLabel = browserEmptyLabel = null;
            browserSelection = null;
            browserRowLines = null;
        }
    }
}
