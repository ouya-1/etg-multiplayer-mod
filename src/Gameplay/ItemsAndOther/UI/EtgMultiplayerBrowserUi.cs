using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly BrowserControlsManager browserControls = new BrowserControlsManager();
        private dfButton browserJoin { get { return browserControls.Join; } }

        private sealed class BrowserControlsManager
        {
            private NetworkAddressTextbox browserSearch;
            private dfButton browserJoin, browserPrevious, browserNext, browserJoinable, browserCompatible, browserDistance;
            private dfLabel browserDetails;
            private dfTextureSprite[] browserIcons;
            private dfTextureSprite browserSearchIcon, browserStateIcon;
            private int browserPage;
            private bool browserFilterDirty = true;

            internal NetworkAddressTextbox Search { get { return browserSearch; } }
            internal dfButton Join { get { return browserJoin; } }
            internal dfButton Previous { get { return browserPrevious; } }
            internal dfButton Next { get { return browserNext; } }
            internal dfButton Joinable { get { return browserJoinable; } }
            internal dfButton Compatible { get { return browserCompatible; } }
            internal dfButton Distance { get { return browserDistance; } }
            internal dfLabel Details { get { return browserDetails; } }
            internal dfTextureSprite SearchIcon { get { return browserSearchIcon; } }
            internal dfTextureSprite StateIcon { get { return browserStateIcon; } }
            internal int Page { get { return browserPage; } }
            internal bool FilterDirty { get { return browserFilterDirty; } }

            internal dfTextureSprite IconAt(int row) { return browserIcons[row]; }

            internal void HideIcons()
            {
                if (browserIcons != null)
                    foreach (dfTextureSprite icon in browserIcons) icon.IsVisible = false;
            }

            internal void DirectoryChanged()
            {
                browserFilterDirty = true;
                browserPage = 0;
            }

            private void FilterChanged(EtgMultiplayerPlugin owner)
            {
                browserPage = 0;
                browserFilterDirty = true;
                owner.RequestSteamDirectory(true);
            }

            internal void FilterRebuilt(EtgMultiplayerPlugin owner)
            {
                browserFilterDirty = false;
                owner.browserFilterRevision = owner.directoryRevision;
                browserPage = Mathf.Clamp(browserPage, 0,
                    Math.Max(0, (owner.browserUiDisplayState.browserFiltered.Count - 1) / BrowserRowsPerPage));
            }

            internal bool EnsureBuilt(EtgMultiplayerPlugin owner)
            {
                if (owner.networkMenu == null || browserSearch != null) return false;
                browserSearch = owner.networkMenu.AddControl<NetworkAddressTextbox>();
                browserSearch.name = "EtgmBrowserSearch";
                browserSearch.Font = owner.networkMainMenu.NewGameButton.Font;
                browserSearch.Atlas = owner.networkAddressInput.Atlas;
                browserSearch.BackgroundSprite = browserSearch.SelectionSprite = "input-fill";
                browserSearch.TextScale = owner.networkMainMenu.NewGameButton.TextScale * 0.65f;
                LobbyInputStyle(browserSearch);
                browserSearch.Padding = new RectOffset(40, 12, 6, 4);
                browserSearch.Pivot = dfPivotPoint.TopLeft;
                browserSearch.MaxLength = 48;
                browserSearch.Text = "";
                browserSearch.SelectOnFocus = true;
                browserSearch.CanFocus = browserSearch.IsInteractive = true;
                browserSearch.IsVisible = false;
                browserSearchIcon = owner.networkMenu.AddControl<dfTextureSprite>();
                browserSearchIcon.name = "EtgmBrowserSearchIcon";
                browserSearchIcon.Texture = owner.LobbySprite("browser_search", true);
                browserSearchIcon.IsInteractive = false;
                browserSearchIcon.Size = new Vector2(16f, 16f);
                browserStateIcon = owner.networkMenu.AddControl<dfTextureSprite>();
                browserStateIcon.name = "EtgmBrowserStateIcon";
                browserStateIcon.IsInteractive = false;
                browserStateIcon.Size = new Vector2(24f, 24f);
                browserJoinable = owner.CreateNetworkMenuButton("EtgmBrowserJoinable", delegate
                {
                    owner.directoryOnlyJoinable = !owner.directoryOnlyJoinable;
                    FilterChanged(owner);
                });
                browserCompatible = owner.CreateNetworkMenuButton("EtgmBrowserCompatible", delegate
                {
                    owner.directoryOnlyCompatible = !owner.directoryOnlyCompatible;
                    FilterChanged(owner);
                });
                browserDistance = owner.CreateNetworkMenuButton("EtgmBrowserDistance", delegate
                {
                    owner.directoryNearby = !owner.directoryNearby;
                    FilterChanged(owner);
                });
                browserPrevious = owner.CreateNetworkMenuButton("EtgmBrowserPrevious",
                    delegate { if (browserPage > 0) browserPage--; });
                browserNext = owner.CreateNetworkMenuButton("EtgmBrowserNext",
                    delegate { if ((browserPage + 1) * BrowserRowsPerPage < owner.browserUiDisplayState.browserFiltered.Count) browserPage++; });
                browserJoin = owner.CreateNetworkMenuButton("EtgmBrowserJoin",
                    delegate
                    {
                        SteamRoomListing selected = owner.SelectedBrowserRoom();
                        if (selected != null && selected.Joinable) owner.JoinDirectoryRoom(selected.Id);
                    });
                browserDetails = owner.CreateNetworkMenuLabel("EtgmBrowserDetails");
                browserDetails.ProcessMarkup = false;
                browserIcons = new dfTextureSprite[owner.networkSteamRoomRows.Length];
                for (int i = 0; i < browserIcons.Length; i++)
                {
                    browserIcons[i] = owner.networkMenu.AddControl<dfTextureSprite>();
                    browserIcons[i].name = "EtgmBrowserRoomIcon" + i;
                    browserIcons[i].IsInteractive = false;
                    browserIcons[i].CanFocus = false;
                    browserIcons[i].Size = new Vector2(16f, 16f);
                    browserIcons[i].IsVisible = false;
                    owner.networkSteamRoomRows[i].Padding = new RectOffset(30, 8, 0, 0);
                }
                return true;
            }

            // The menu owns the widgets, not the current page or filter cache.
            internal void ClearForRebuild()
            {
                browserSearch = null;
                browserIcons = null;
                browserSearchIcon = browserStateIcon = null;
                browserJoin = browserPrevious = browserNext = browserJoinable = browserCompatible = browserDistance = null;
                browserDetails = null;
            }
        }

        private sealed class BrowserUiDisplayState
        {
            internal readonly List<SteamRoomListing> browserFiltered = new List<SteamRoomListing>();
            internal dfLabel[] browserColumnTitles;
            internal dfLabel[,] browserCells;
            internal dfLabel browserDetailTitle, browserPageLabel, browserEmptyLabel;
            internal dfTextureSprite browserSelection;
            internal dfTextureSprite[] browserRowLines;
        }

        private readonly BrowserUiDisplayState browserUiDisplayState = new BrowserUiDisplayState();
        private string browserSelectedId = "";
        private const int BrowserRowsPerPage = 5;
        // 设计 §5.2：房名搜索是本地 300 ms 防抖搜索；过滤/排序只在输入落定或目录结果变化时重算，
        // 不在每帧重建整张表。
        private string browserSearchTerm = "";
        private string browserSearchApplied = "";
        private float browserSearchDueAt = -1f;
        private uint browserFilterRevision = uint.MaxValue;

        private void EnsureBrowserControls()
        {
            if (!browserControls.EnsureBuilt(this)) return;
            browserUiDisplayState.browserColumnTitles = new dfLabel[5];
            for (int i = 0; i < browserUiDisplayState.browserColumnTitles.Length; i++)
                browserUiDisplayState.browserColumnTitles[i] = CreateNetworkMenuLabel("EtgmBrowserColumn" + i);
            browserUiDisplayState.browserCells = new dfLabel[BrowserRowsPerPage, 6];
            for (int row = 0; row < BrowserRowsPerPage; row++)
                for (int col = 0; col < 6; col++)
                    browserUiDisplayState.browserCells[row, col] = CreateNetworkMenuLabel("EtgmBrowserCell" + row + "_" + col);
            browserUiDisplayState.browserDetailTitle = CreateNetworkMenuLabel("EtgmBrowserDetailTitle");
            browserUiDisplayState.browserDetailTitle.Text = MenuText("ROOM DETAILS", "房间详情");
            browserUiDisplayState.browserPageLabel = CreateNetworkMenuLabel("EtgmBrowserPage");
            browserUiDisplayState.browserEmptyLabel = CreateNetworkMenuLabel("EtgmBrowserEmpty");
            browserUiDisplayState.browserEmptyLabel.TextAlignment = TextAlignment.Center;
            // 选中行左侧 3 像素黄铜竖条（行底色另按状态着色，见 UpdateBrowser）。
            browserUiDisplayState.browserSelection = LobbyImage(networkMenu, "EtgmDecorSelection", Texture2D.whiteTexture, UiTheme.Brass);
            browserUiDisplayState.browserRowLines = new dfTextureSprite[BrowserRowsPerPage];
            for (int i = 0; i < BrowserRowsPerPage; i++)
                browserUiDisplayState.browserRowLines[i] = LobbyImage(networkMenu, "EtgmDecorRowLine" + i, Texture2D.whiteTexture,
                    UiTheme.Line);
            SetBrowserControlsVisible(false);
        }

        private void SetBrowserControlsVisible(bool visible)
        {
            foreach (dfControl control in new dfControl[] { browserControls.Search, browserControls.Joinable, browserControls.Compatible,
                browserControls.Distance, browserControls.Previous, browserControls.Next, browserJoin, browserControls.Details,
                browserControls.SearchIcon, browserControls.StateIcon })
                if (control != null) control.IsVisible = visible;
            if (browserUiDisplayState.browserColumnTitles != null)
                foreach (dfLabel label in browserUiDisplayState.browserColumnTitles) label.IsVisible = visible;
            if (browserUiDisplayState.browserCells != null)
                foreach (dfLabel label in browserUiDisplayState.browserCells) label.IsVisible = visible;
            foreach (dfControl c in new dfControl[] { browserUiDisplayState.browserDetailTitle, browserUiDisplayState.browserPageLabel, browserUiDisplayState.browserEmptyLabel, browserUiDisplayState.browserSelection })
                if (c != null) c.IsVisible = visible;
            if (browserUiDisplayState.browserRowLines != null)
                foreach (dfTextureSprite line in browserUiDisplayState.browserRowLines) line.IsVisible = visible;
            if (!visible) browserControls.HideIcons();
        }

        private SteamRoomListing SelectedBrowserRoom()
        {
            foreach (SteamRoomListing room in browserUiDisplayState.browserFiltered)
                if (room.Id == browserSelectedId) return room;
            return null;
        }

        // Heading and cells share each boundary; no separately rounded column widths.
        private static readonly float[] browserColumnEdges = { 0f, 0.42f, 0.54f, 0.70f, 0.86f, 1f };

        private void LayoutBrowser(LobbyLayout page, float width, Vector2 screen, float s)
        {
            // width 是顶栏扣除固定像素角标后的安全右界；卡片与筛选行使用整页宽度。
            LobbyPlace(networkSteamCreateButton, width - 366,
                LobbyMetrics.LobbyTopActionY(LobbyMetrics.LobbyScreenScale(s, screen.y, Screen.height)), 220, 44, s);
            LobbyActionStyle(networkSteamCreateButton, LobbyButtonKind.Secondary, "browser_create", true);
            float right = page.Width - LobbyMetrics.LobbyMargin;
            LobbyPlace(browserControls.Search, LobbyMetrics.LobbyMargin, 158, right - LobbyMetrics.LobbyMargin - 844, LobbyMetrics.LobbyRow, s);
            browserControls.Search.TextScale = LobbyMetrics.LobbyTextScale(18f, browserControls.Search.Font.FontSize, LobbyPixelsPerUnit(browserControls.Search));
            browserControls.Search.Padding = new RectOffset(Mathf.RoundToInt(44f * s), 12, 6, 4);
            LobbySyncRing(menuSearchRing, browserControls.Search, s);
            LobbyPlace(browserControls.SearchIcon, LobbyMetrics.LobbyMargin + 10, 168, 24, 24, s);
            LobbyPlace(browserControls.Joinable, right - 828, 158, 208, LobbyMetrics.LobbyRow, s);
            LobbyPlace(browserControls.Compatible, right - 604, 158, 228, LobbyMetrics.LobbyRow, s);
            LobbyPlace(browserControls.Distance, right - 360, 158, 188, LobbyMetrics.LobbyRow, s);
            LobbyPlace(networkSteamBrowseButton, right - 156, 158, 156, LobbyMetrics.LobbyRow, s);
            SetLobbyCheck(browserControls.Joinable, directoryOnlyJoinable ? LobbyCheckState.Checked : LobbyCheckState.Unchecked,
                MenuText("Joinable", "仅可加入"), true);
            SetLobbyCheck(browserControls.Compatible, directoryOnlyCompatible ? LobbyCheckState.Checked : LobbyCheckState.Unchecked,
                MenuText("Compatible", "仅兼容"), true);
            LobbyActionStyle(browserControls.Distance, LobbyButtonKind.Secondary);
            LobbyActionStyle(networkSteamBrowseButton, LobbyButtonKind.Secondary, "browser_refresh", true);
            LobbyPlace(networkSteamStatus, LobbyMetrics.LobbyMargin, 208, page.Width - 2 * LobbyMetrics.LobbyMargin, 26, s);
            LobbyLabelStyle(networkSteamStatus, 15);
            networkSteamStatus.Color = LobbyMuted;

            const float top = 238f;
            float left = LobbyMetrics.LobbyMargin + LobbyMetrics.LobbyGap, listWidth = page.LeftWidth - 2 * LobbyMetrics.LobbyGap;
            LobbyPlaceFrame(menuListFrame, LobbyMetrics.LobbyMargin, top, page.LeftWidth, page.Bottom - top, s);
            LobbyPlaceFrame(menuDetailFrame, page.RightX, top, page.RightWidth, page.Bottom - top, s);
            LobbyPlaceRaw(menuHeaderRule, left * s, (top + 38) * s, listWidth * s, LobbyLine(s));
            for (int col = 0; col < browserUiDisplayState.browserColumnTitles.Length; col++)
            {
                float start = browserColumnEdges[col], end = browserColumnEdges[col + 1];
                float x = left + 32 + (listWidth - 32) * start;
                float cellWidth = (listWidth - 32) * (end - start) - 8;
                LobbyPlace(browserUiDisplayState.browserColumnTitles[col], x, top + 9, cellWidth, 26, s);
                LobbyLabelStyle(browserUiDisplayState.browserColumnTitles[col], 15);
                browserUiDisplayState.browserColumnTitles[col].Color = LobbyMuted;
                for (int row = 0; row < BrowserRowsPerPage; row++)
                {
                    float y = top + 44 + 54 * row;
                    if (col == 0)
                    {
                        LobbyPlace(networkSteamRoomRows[row], left, y, listWidth, LobbyMetrics.LobbyAction, s);
                        LobbyActionStyle(networkSteamRoomRows[row], LobbyButtonKind.Row);
                        LobbyPlace(browserUiDisplayState.browserRowLines[row], left, y + 51, listWidth, 1, s);
                        LobbyPlace(browserControls.IconAt(row), left + 6, y + 14, 20, 20, s);
                        LobbyPlace(browserUiDisplayState.browserCells[row, 0], x, y, cellWidth, 24, s);
                        LobbyLabelMetrics(browserUiDisplayState.browserCells[row, 0], 18);
                        LobbyPlace(browserUiDisplayState.browserCells[row, 1], x, y + 24, cellWidth, 24, s);
                        LobbyLabelMetrics(browserUiDisplayState.browserCells[row, 1], 14);
                    }
                    else
                    {
                        LobbyPlace(browserUiDisplayState.browserCells[row, col + 1], x, y + 12, cellWidth, 26, s);
                        LobbyLabelMetrics(browserUiDisplayState.browserCells[row, col + 1], 16);
                    }
                }
            }
            bool repair = steamAvailabilityReason == SteamGameBridge.InstallFailure;
            LobbyPlace(browserControls.StateIcon, left + listWidth / 2 - 44, top + 86, 88, 88, s);
            LobbyPlace(browserUiDisplayState.browserEmptyLabel, left + LobbyMetrics.LobbyGap, top + (repair ? 58 : 192), listWidth - 2 * LobbyMetrics.LobbyGap,
                repair ? 232 : 60, s);
            LobbyLabelStyle(browserUiDisplayState.browserEmptyLabel, repair ? 18 : 20);
            browserUiDisplayState.browserEmptyLabel.WordWrap = repair;
            browserUiDisplayState.browserEmptyLabel.Color = !string.IsNullOrEmpty(directoryError) ? LobbyCoral : LobbyMuted;

            float pagerY = page.Bottom - LobbyMetrics.LobbyGap - LobbyMetrics.LobbyRow;
            LobbyPlace(browserUiDisplayState.browserPageLabel, left, pagerY + 10, listWidth - 148, 24, s);
            LobbyLabelStyle(browserUiDisplayState.browserPageLabel, 16);
            browserUiDisplayState.browserPageLabel.Color = LobbyMuted;
            LobbyPlace(browserControls.Previous, left + listWidth - 128, pagerY, 56, LobbyMetrics.LobbyRow, s);
            LobbyPlace(browserControls.Next, left + listWidth - 56, pagerY, 56, LobbyMetrics.LobbyRow, s);
            LobbyActionStyle(browserControls.Previous, LobbyButtonKind.Secondary);
            LobbyActionStyle(browserControls.Next, LobbyButtonKind.Secondary);

            float detailX = page.RightX + LobbyMetrics.LobbyGap, detailWidth = page.RightWidth - 2 * LobbyMetrics.LobbyGap;
            LobbyPlace(menuGate, detailX, top + LobbyMetrics.LobbyGap, 64, 64, s);
            LobbyPlace(browserUiDisplayState.browserDetailTitle, detailX + 80, top + 32, detailWidth - 80, 32, s);
            LobbyHeading(browserUiDisplayState.browserDetailTitle, 22);
            float detailsY = top + 96;
            LobbyPlace(browserControls.Details, detailX, detailsY, detailWidth, page.Bottom - LobbyMetrics.LobbyGap - detailsY, s);
            LobbyLabelStyle(browserControls.Details, 18);
            browserControls.Details.WordWrap = true;
        }

        private bool BrowserFilterDue()
        {
            if (browserControls.FilterDirty || browserFilterRevision != directoryRevision) return true;
            return browserSearchApplied != browserSearchTerm
                && browserSearchDueAt >= 0f && Time.unscaledTime >= browserSearchDueAt;
        }

        // 设计 §5.2：搜索是本地 300 ms 防抖搜索，过滤/排序结果只在输入落定或目录结果更新后重算。
        private void RefreshBrowserFilter()
        {
            string term = SteamRoomText.Clean(browserControls.Search == null ? "" : browserControls.Search.Text, 48);
            if (term != browserSearchTerm)
            {
                browserSearchTerm = term;
                browserSearchDueAt = Time.unscaledTime + 0.3f;
            }
            if (!BrowserFilterDue()) return;
            browserUiDisplayState.browserFiltered.Clear();
            foreach (SteamRoomListing room in directoryRooms)
                if ((term.Length == 0 || room.Name.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                    && (!directoryOnlyJoinable || room.Joinable)
                    && (!directoryOnlyCompatible || room.Compatible))
                    browserUiDisplayState.browserFiltered.Add(room);
            browserSearchApplied = term;
            browserSearchDueAt = -1f;
            browserControls.FilterRebuilt(this);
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
            if (browserControls.Search == null) return;
            RefreshBrowserFilter();
            bool english = !UiLanguageIsChinese();
            bool repair = steamAvailabilityReason == SteamGameBridge.InstallFailure;
            browserUiDisplayState.browserColumnTitles[0].Text = MenuText("ROOM", "房间");
            browserUiDisplayState.browserColumnTitles[1].Text = MenuText("SLOTS", "人数");
            browserUiDisplayState.browserColumnTitles[2].Text = english ? "EST. PING" : "预测延迟";
            browserUiDisplayState.browserColumnTitles[3].Text = MenuText("VERSION", "版本");
            browserUiDisplayState.browserColumnTitles[4].Text = MenuText("STATUS", "状态");
            browserUiDisplayState.browserDetailTitle.Text = MenuText("ROOM DETAILS", "房间详情");
            browserControls.Distance.Text = directoryNearby
                ? MenuText("Scope: Nearby", "范围：附近")
                : MenuText("Scope: Global", "范围：全球");
            browserUiDisplayState.browserSelection.IsVisible = false;
            for (int i = 0; i < networkSteamRoomRows.Length; i++)
            {
                int index = browserControls.Page * BrowserRowsPerPage + i;
                dfButton row = networkSteamRoomRows[i];
                bool visible = !repair && i < BrowserRowsPerPage && index < browserUiDisplayState.browserFiltered.Count;
                row.IsVisible = visible;
                browserControls.IconAt(i).IsVisible = visible;
                // 最后一行的分隔线正好落在列表框下沿，让框线自己收尾。
                browserUiDisplayState.browserRowLines[i].IsVisible = visible && i < BrowserRowsPerPage - 1;
                for (int col = 0; col < 6; col++) browserUiDisplayState.browserCells[i, col].IsVisible = visible;
                if (!visible) continue;
                SteamRoomListing room = browserUiDisplayState.browserFiltered[index];
                row.IsEnabled = true; // Disabled rooms can still be inspected.
                row.Text = "";
                // 行底色：默认 Surface、悬停 SurfaceHover（见 LobbyButtonKind.Row）、选中 SurfaceRaised + 黄铜竖条；
                // 进不去的房间（满员 / 版本不符）用 Disabled 底，仍可点开看详情。
                row.NormalBackgroundColor = !room.Joinable ? UiTheme.Disabled
                    : room.Id == browserSelectedId ? UiTheme.SurfaceRaised : UiTheme.Surface;
                browserUiDisplayState.browserCells[i, 0].Text = FitLobbyLabel(browserUiDisplayState.browserCells[i, 0], room.Name);
                browserUiDisplayState.browserCells[i, 1].Text = FitLobbyLabel(browserUiDisplayState.browserCells[i, 1],
                    BrowserDifficultyText(room) + MenuText(" · Host: ", " · 房主：") + room.Host);
                browserUiDisplayState.browserCells[i, 2].Text = room.Members + " / " + room.Capacity;
                browserUiDisplayState.browserCells[i, 3].Text = FitLobbyLabel(browserUiDisplayState.browserCells[i, 3], room.PingText(english));
                browserUiDisplayState.browserCells[i, 4].Text = room.Compatible ? (english ? "Match" : "一致") : (english ? "Mismatch" : "不兼容");
                browserUiDisplayState.browserCells[i, 5].Text = room.Joinable ? MenuText("Waiting", "等待中")
                    : room.Members >= room.Capacity ? MenuText("Full", "已满员") : MenuText("Closed", "不可加入");
                // 房名奶白、副行 Muted；「一致 / 等待中」是成功态用薄荷绿，「不兼容」是失败态用绯红。
                browserUiDisplayState.browserCells[i, 0].Color = room.Joinable ? LobbyInk : LobbyMuted;
                browserUiDisplayState.browserCells[i, 1].Color = LobbyMuted;
                browserUiDisplayState.browserCells[i, 2].Color = room.Compatible ? LobbyInk : LobbyMuted;
                browserUiDisplayState.browserCells[i, 3].Color = room.Compatible ? LobbyInk : LobbyMuted;
                browserUiDisplayState.browserCells[i, 4].Color = room.Compatible ? LobbyMint : LobbyCoral;
                browserUiDisplayState.browserCells[i, 5].Color = room.Joinable ? LobbyMint : LobbyMuted;
                if (room.Id == browserSelectedId)
                {
                    browserUiDisplayState.browserSelection.IsVisible = true;
                    browserUiDisplayState.browserSelection.RelativePosition = row.RelativePosition;
                    browserUiDisplayState.browserSelection.Size = new Vector2(3 * PanelLayoutScale(networkMenu.Size), row.Height);
                }
                Texture2D icon = LobbySprite(room.Joinable
                    ? directoryFriends ? "browser_friends" : "browser_public"
                    : room.Compatible ? "browser_full" : "browser_version", true);
                browserControls.IconAt(i).Texture = icon != null ? icon : Texture2D.whiteTexture;
                browserControls.IconAt(i).Color = icon != null ? Color.white : (Color)UiTheme.Faint;
            }
            SteamRoomListing selected = SelectedBrowserRoom();
            int busyFrame = directoryBusy ? (((int)(Time.unscaledTime * 8f)) & 3) : 0;
            Texture2D state = LobbySprite(selected != null
                ? (selected.Joinable ? "browser_join" : "browser_full")
                : directoryBusy ? "browser_busy_" + busyFrame
                : !string.IsNullOrEmpty(directoryError) ? "browser_stamp_error" : "browser_stamp_empty", true);
            browserControls.StateIcon.Texture = state != null ? state : Texture2D.whiteTexture;
            browserControls.StateIcon.Color = state != null ? Color.white : (Color)UiTheme.Faint;
            browserControls.StateIcon.IsVisible = browserUiDisplayState.browserFiltered.Count == 0 && !repair;
            browserUiDisplayState.browserEmptyLabel.IsVisible = repair || browserUiDisplayState.browserFiltered.Count == 0;
            browserUiDisplayState.browserEmptyLabel.Text = repair ? SteamAvailabilityDetail()
                : directoryBusy ? MenuText("Searching rooms...", "正在查询房间...")
                : !string.IsNullOrEmpty(directoryError) ? MenuText("Room search failed", "房间查询失败")
                : MenuText("No matching rooms found", "暂无符合条件的房间");
            browserControls.Details.Text = selected == null ? MenuText("No room selected", "未选择房间")
                : FitLobbyLabel(browserControls.Details, selected.Name) + "\n"
                    + MenuText("Difficulty  ", "难度  ") + BrowserDifficultyText(selected) + "\n"
                    + MenuText("Host     ", "房主  ") + SteamRoster.FitDisplayWidth(selected.Host, 18) + "\n"
                    + MenuText("Players  ", "人数  ") + selected.Members + " / " + selected.Capacity + "\n"
                    + MenuText("Mode     ", "模式  ") + BrowserModeText(selected) + "\n"
                    + (english ? "Predicted ping: " : "预测延迟：") + selected.PingText(english) + "\n"
                    + selected.VersionText(english, ActiveSteamTransportCapability, RecoveryFormat);
            bool validating = directoryJoinTarget.Length > 0;
            browserJoin.IsEnabled = !repair && selected != null && selected.Joinable && !directoryBusy && !validating;
            browserJoin.Text = validating ? MenuText("VERIFYING...", "验证房间...") : MenuText("JOIN SELECTED", "加入房间");
            browserControls.Previous.Text = "<";
            browserControls.Next.Text = ">";
            browserControls.Previous.IsEnabled = browserControls.Page > 0;
            browserControls.Next.IsEnabled = (browserControls.Page + 1) * BrowserRowsPerPage < browserUiDisplayState.browserFiltered.Count;
            browserUiDisplayState.browserPageLabel.Text = browserUiDisplayState.browserFiltered.Count == 0 ? "0 / 0"
                : (browserControls.Page * BrowserRowsPerPage + 1) + " - "
                    + Math.Min((browserControls.Page + 1) * BrowserRowsPerPage, browserUiDisplayState.browserFiltered.Count)
                    + " / " + browserUiDisplayState.browserFiltered.Count;
            string note = BrowserRefreshNote();
            networkSteamStatus.Text = repair ? (english ? "Steam Sockets unavailable" : "Steam Sockets 不可用")
                : (directoryBusy ? MenuText("SEARCHING ROOMS...", "正在查询房间…")
                : !string.IsNullOrEmpty(directoryError) ? directoryError
                : browserUiDisplayState.browserFiltered.Count == 0 ? MenuText("NO ROOMS MATCH.", "没有符合条件的房间。")
                : browserUiDisplayState.browserFiltered.Count + MenuText(" RESULTS IN THIS SEARCH", " 条本次查询结果")) + note;
        }

        private void SelectBrowserRow(int visibleIndex)
        {
            int index = browserControls.Page * BrowserRowsPerPage + visibleIndex;
            if (index >= 0 && index < browserUiDisplayState.browserFiltered.Count) browserSelectedId = browserUiDisplayState.browserFiltered[index].Id;
        }

        private void ClearBrowserPresentation()
        {
            browserUiDisplayState.browserColumnTitles = null;
            browserUiDisplayState.browserCells = null;
            browserUiDisplayState.browserDetailTitle = browserUiDisplayState.browserPageLabel = browserUiDisplayState.browserEmptyLabel = null;
            browserUiDisplayState.browserSelection = null;
            browserUiDisplayState.browserRowLines = null;
        }
    }
}
