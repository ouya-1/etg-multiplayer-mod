using System;
using System.Collections.Generic;
using UnityEngine;
using RoomBrowserNative = EtgMultiplayer.EtgMultiplayerPlugin.RoomBrowserHost;
using RoomBrowserDisplay = EtgMultiplayer.EtgMultiplayerPlugin.BrowserUiDisplayState;

namespace EtgMultiplayer
{
    internal static class RoomBrowserPresentation
    {
        private const int BrowserRowsPerPage = 5;

        internal sealed class BrowserControlsManager
        {
            // Both managers follow the lifetime of the same plugin, not a particular menu root.
            private EtgMultiplayer.LobbyChromePresentation chrome;

            internal EtgMultiplayer.LobbyChromePresentation Chrome(EtgMultiplayer.EtgMultiplayerPlugin.LobbyChromePort host)
            {
                if (chrome == null) chrome = new EtgMultiplayer.LobbyChromePresentation(host);
                return chrome;
            }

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

            private void FilterChanged(RoomBrowserNative host)
            {
                browserPage = 0;
                browserFilterDirty = true;
                host.RequestDirectory();
            }

            internal void FilterRebuilt(RoomBrowserNative host)
            {
                browserFilterDirty = false;
                host.Display.browserFilterRevision = host.Revision;
                browserPage = Mathf.Clamp(browserPage, 0,
                    Math.Max(0, (host.Display.browserFiltered.Count - 1) / BrowserRowsPerPage));
            }

            internal bool EnsureBuilt(RoomBrowserNative host)
            {
                if (host.Menu == null || browserSearch != null) return false;
                browserSearch = host.Menu.AddControl<NetworkAddressTextbox>();
                browserSearch.name = "EtgmBrowserSearch";
                browserSearch.Font = host.Template.Font;
                browserSearch.Atlas = host.InputAtlas;
                browserSearch.BackgroundSprite = browserSearch.SelectionSprite = "input-fill";
                browserSearch.TextScale = host.Template.TextScale * 0.65f;
                RoomBrowserNative.StyleInput(browserSearch);
                browserSearch.Padding = new RectOffset(40, 12, 6, 4);
                browserSearch.Pivot = dfPivotPoint.TopLeft;
                browserSearch.MaxLength = 48;
                browserSearch.Text = "";
                browserSearch.SelectOnFocus = true;
                browserSearch.CanFocus = browserSearch.IsInteractive = true;
                browserSearch.IsVisible = false;
                browserSearchIcon = host.Menu.AddControl<dfTextureSprite>();
                browserSearchIcon.name = "EtgmBrowserSearchIcon";
                browserSearchIcon.Texture = host.Sprite("browser_search");
                browserSearchIcon.IsInteractive = false;
                browserSearchIcon.Size = new Vector2(16f, 16f);
                browserStateIcon = host.Menu.AddControl<dfTextureSprite>();
                browserStateIcon.name = "EtgmBrowserStateIcon";
                browserStateIcon.IsInteractive = false;
                browserStateIcon.Size = new Vector2(24f, 24f);
                browserJoinable = host.Button("EtgmBrowserJoinable", delegate
                {
                    host.OnlyJoinable = !host.OnlyJoinable;
                    FilterChanged(host);
                });
                browserCompatible = host.Button("EtgmBrowserCompatible", delegate
                {
                    host.OnlyCompatible = !host.OnlyCompatible;
                    FilterChanged(host);
                });
                browserDistance = host.Button("EtgmBrowserDistance", delegate
                {
                    host.Nearby = !host.Nearby;
                    FilterChanged(host);
                });
                browserPrevious = host.Button("EtgmBrowserPrevious",
                    delegate { if (browserPage > 0) browserPage--; });
                browserNext = host.Button("EtgmBrowserNext",
                    delegate { if ((browserPage + 1) * BrowserRowsPerPage < host.Display.browserFiltered.Count) browserPage++; });
                browserJoin = host.Button("EtgmBrowserJoin",
                    delegate
                    {
                        SteamRoomListing selected = SelectedBrowserRoom(host.Display);
                        if (CanVerifyRoom(host, selected)) host.VerifyRoom(selected.Id);
                    });
                browserDetails = host.Label("EtgmBrowserDetails");
                browserDetails.ProcessMarkup = false;
                browserIcons = new dfTextureSprite[host.RoomRows.Length];
                for (int i = 0; i < browserIcons.Length; i++)
                {
                    browserIcons[i] = host.Menu.AddControl<dfTextureSprite>();
                    browserIcons[i].name = "EtgmBrowserRoomIcon" + i;
                    browserIcons[i].IsInteractive = false;
                    browserIcons[i].CanFocus = false;
                    browserIcons[i].Size = new Vector2(16f, 16f);
                    browserIcons[i].IsVisible = false;
                    host.RoomRows[i].Padding = new RectOffset(30, 8, 0, 0);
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

        internal static void EnsureBrowserControls(RoomBrowserNative host)
        {
            BrowserControlsManager controls = host.Controls;
            RoomBrowserDisplay state = host.Display;
            if (!controls.EnsureBuilt(host)) return;
            state.browserColumnTitles = new dfLabel[5];
            for (int i = 0; i < state.browserColumnTitles.Length; i++)
                state.browserColumnTitles[i] = host.Label("EtgmBrowserColumn" + i);
            state.browserCells = new dfLabel[BrowserRowsPerPage, 6];
            for (int row = 0; row < BrowserRowsPerPage; row++)
                for (int col = 0; col < 6; col++)
                    state.browserCells[row, col] = host.Label("EtgmBrowserCell" + row + "_" + col);
            state.browserDetailTitle = host.Label("EtgmBrowserDetailTitle");
            state.browserDetailTitle.Text = RoomBrowserNative.Text("ROOM DETAILS", "房间详情");
            state.browserPageLabel = host.Label("EtgmBrowserPage");
            state.browserEmptyLabel = host.Label("EtgmBrowserEmpty");
            state.browserEmptyLabel.TextAlignment = TextAlignment.Center;
            // 选中行左侧 3 像素黄铜竖条（行底色另按状态着色，见 UpdateBrowser）。
            state.browserSelection = host.Decor("EtgmDecorSelection", UiTheme.Brass);
            state.browserRowLines = new dfTextureSprite[BrowserRowsPerPage];
            for (int i = 0; i < BrowserRowsPerPage; i++)
                state.browserRowLines[i] = host.Decor("EtgmDecorRowLine" + i, UiTheme.Line);
            SetBrowserControlsVisible(controls, state, false);
        }

        internal static void SetBrowserControlsVisible(BrowserControlsManager controls, RoomBrowserDisplay state, bool visible)
        {
            foreach (dfControl control in new dfControl[] { controls.Search, controls.Joinable, controls.Compatible,
                controls.Distance, controls.Previous, controls.Next, controls.Join, controls.Details,
                controls.SearchIcon, controls.StateIcon })
                if (control != null) control.IsVisible = visible;
            if (state.browserColumnTitles != null)
                foreach (dfLabel label in state.browserColumnTitles) label.IsVisible = visible;
            if (state.browserCells != null)
                foreach (dfLabel label in state.browserCells) label.IsVisible = visible;
            foreach (dfControl c in new dfControl[] { state.browserDetailTitle, state.browserPageLabel, state.browserEmptyLabel, state.browserSelection })
                if (c != null) c.IsVisible = visible;
            if (state.browserRowLines != null)
                foreach (dfTextureSprite line in state.browserRowLines) line.IsVisible = visible;
            if (!visible) controls.HideIcons();
        }

        private static SteamRoomListing SelectedBrowserRoom(RoomBrowserDisplay state)
        {
            foreach (SteamRoomListing room in state.browserFiltered)
                if (room.Id == state.browserSelectedId) return room;
            return null;
        }

        private static bool CanVerifyRoom(RoomBrowserNative host, SteamRoomListing selected)
        {
            return selected != null && selected.Joinable && !host.NeedsRepair && !host.Busy && !host.Validating;
        }

        // Heading and cells share each boundary; no separately rounded column widths.
        private static readonly float[] browserColumnEdges = { 0f, 0.42f, 0.54f, 0.70f, 0.86f, 1f };

        internal static void LayoutBrowser(RoomBrowserNative host, LobbyLayout page, float width, Vector2 screen, float s)
        {
            BrowserControlsManager controls = host.Controls;
            RoomBrowserDisplay state = host.Display;
            // width 是顶栏扣除固定像素角标后的安全右界；卡片与筛选行使用整页宽度。
            RoomBrowserNative.Place(host.Create, width - 366,
                LobbyMetrics.LobbyTopActionY(LobbyMetrics.LobbyScreenScale(s, screen.y, Screen.height)), 220, 44, s);
            host.Secondary(host.Create, "browser_create");
            float right = page.Width - LobbyMetrics.LobbyMargin;
            RoomBrowserNative.Place(controls.Search, LobbyMetrics.LobbyMargin, 158, right - LobbyMetrics.LobbyMargin - 844, LobbyMetrics.LobbyRow, s);
            controls.Search.TextScale = LobbyMetrics.LobbyTextScale(18f, controls.Search.Font.FontSize, RoomBrowserNative.PixelsPerUnit(controls.Search));
            controls.Search.Padding = new RectOffset(Mathf.RoundToInt(44f * s), 12, 6, 4);
            host.SyncSearchRing(controls.Search, s);
            RoomBrowserNative.Place(controls.SearchIcon, LobbyMetrics.LobbyMargin + 10, 168, 24, 24, s);
            RoomBrowserNative.Place(controls.Joinable, right - 828, 158, 208, LobbyMetrics.LobbyRow, s);
            RoomBrowserNative.Place(controls.Compatible, right - 604, 158, 228, LobbyMetrics.LobbyRow, s);
            RoomBrowserNative.Place(controls.Distance, right - 360, 158, 188, LobbyMetrics.LobbyRow, s);
            RoomBrowserNative.Place(host.Browse, right - 156, 158, 156, LobbyMetrics.LobbyRow, s);
            host.Check(controls.Joinable, host.OnlyJoinable, RoomBrowserNative.Text("Joinable", "仅可加入"));
            host.Check(controls.Compatible, host.OnlyCompatible, RoomBrowserNative.Text("Compatible", "仅兼容"));
            host.Secondary(controls.Distance);
            host.Secondary(host.Browse, "browser_refresh");
            RoomBrowserNative.Place(host.Status, LobbyMetrics.LobbyMargin, 208, page.Width - 2 * LobbyMetrics.LobbyMargin, 26, s);
            RoomBrowserNative.StyleLabel(host.Status, 15);
            host.Status.Color = UiTheme.Muted;

            const float top = 238f;
            float left = LobbyMetrics.LobbyMargin + LobbyMetrics.LobbyGap, listWidth = page.LeftWidth - 2 * LobbyMetrics.LobbyGap;
            host.Frames(page, top, left, listWidth, s);
            for (int col = 0; col < state.browserColumnTitles.Length; col++)
            {
                float start = browserColumnEdges[col], end = browserColumnEdges[col + 1];
                float x = left + 32 + (listWidth - 32) * start;
                float cellWidth = (listWidth - 32) * (end - start) - 8;
                RoomBrowserNative.Place(state.browserColumnTitles[col], x, top + 9, cellWidth, 26, s);
                RoomBrowserNative.StyleLabel(state.browserColumnTitles[col], 15);
                state.browserColumnTitles[col].Color = UiTheme.Muted;
                for (int row = 0; row < BrowserRowsPerPage; row++)
                {
                    float y = top + 44 + 54 * row;
                    if (col == 0)
                    {
                        RoomBrowserNative.Place(host.RoomRows[row], left, y, listWidth, LobbyMetrics.LobbyAction, s);
                        host.StyleRow(host.RoomRows[row]);
                        RoomBrowserNative.Place(state.browserRowLines[row], left, y + 51, listWidth, 1, s);
                        RoomBrowserNative.Place(controls.IconAt(row), left + 6, y + 14, 20, 20, s);
                        RoomBrowserNative.Place(state.browserCells[row, 0], x, y, cellWidth, 24, s);
                        RoomBrowserNative.LabelMetrics(state.browserCells[row, 0], 18);
                        RoomBrowserNative.Place(state.browserCells[row, 1], x, y + 24, cellWidth, 24, s);
                        RoomBrowserNative.LabelMetrics(state.browserCells[row, 1], 14);
                    }
                    else
                    {
                        RoomBrowserNative.Place(state.browserCells[row, col + 1], x, y + 12, cellWidth, 26, s);
                        RoomBrowserNative.LabelMetrics(state.browserCells[row, col + 1], 16);
                    }
                }
            }
            bool repair = host.NeedsRepair;
            RoomBrowserNative.Place(controls.StateIcon, left + listWidth / 2 - 44, top + 86, 88, 88, s);
            RoomBrowserNative.Place(state.browserEmptyLabel, left + LobbyMetrics.LobbyGap, top + (repair ? 58 : 192), listWidth - 2 * LobbyMetrics.LobbyGap,
                repair ? 232 : 60, s);
            RoomBrowserNative.StyleLabel(state.browserEmptyLabel, repair ? 18 : 20);
            state.browserEmptyLabel.WordWrap = repair;
            state.browserEmptyLabel.Color = !string.IsNullOrEmpty(host.Error) ? UiTheme.Crimson : UiTheme.Muted;

            float pagerY = page.Bottom - LobbyMetrics.LobbyGap - LobbyMetrics.LobbyRow;
            RoomBrowserNative.Place(state.browserPageLabel, left, pagerY + 10, listWidth - 148, 24, s);
            RoomBrowserNative.StyleLabel(state.browserPageLabel, 16);
            state.browserPageLabel.Color = UiTheme.Muted;
            RoomBrowserNative.Place(controls.Previous, left + listWidth - 128, pagerY, 56, LobbyMetrics.LobbyRow, s);
            RoomBrowserNative.Place(controls.Next, left + listWidth - 56, pagerY, 56, LobbyMetrics.LobbyRow, s);
            host.Secondary(controls.Previous);
            host.Secondary(controls.Next);

            float detailX = page.RightX + LobbyMetrics.LobbyGap, detailWidth = page.RightWidth - 2 * LobbyMetrics.LobbyGap;
            RoomBrowserNative.Place(host.Gate, detailX, top + LobbyMetrics.LobbyGap, 64, 64, s);
            RoomBrowserNative.Place(state.browserDetailTitle, detailX + 80, top + 32, detailWidth - 80, 32, s);
            RoomBrowserNative.Heading(state.browserDetailTitle, 22);
            float detailsY = top + 96;
            RoomBrowserNative.Place(controls.Details, detailX, detailsY, detailWidth, page.Bottom - LobbyMetrics.LobbyGap - detailsY, s);
            RoomBrowserNative.StyleLabel(controls.Details, 18);
            controls.Details.WordWrap = true;
        }

        private static bool BrowserFilterDue(RoomBrowserNative host, BrowserControlsManager controls, RoomBrowserDisplay state)
        {
            if (controls.FilterDirty || state.browserFilterRevision != host.Revision) return true;
            return state.browserSearchApplied != state.browserSearchTerm
                && state.browserSearchDueAt >= 0f && RoomBrowserNative.Now >= state.browserSearchDueAt;
        }

        // 设计 §5.2：搜索是本地 300 ms 防抖搜索，过滤/排序结果只在输入落定或目录结果更新后重算。
        private static void RefreshBrowserFilter(RoomBrowserNative host, BrowserControlsManager controls, RoomBrowserDisplay state)
        {
            string term = SteamRoomText.Clean(controls.Search == null ? "" : controls.Search.Text, 48);
            if (term != state.browserSearchTerm)
            {
                state.browserSearchTerm = term;
                state.browserSearchDueAt = RoomBrowserNative.Now + 0.3f;
            }
            if (!BrowserFilterDue(host, controls, state)) return;
            state.browserFiltered.Clear();
            foreach (SteamRoomListing room in host.Rooms)
                if ((term.Length == 0 || room.Name.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                    && (!host.OnlyJoinable || room.Joinable)
                    && (!host.OnlyCompatible || room.Compatible))
                    state.browserFiltered.Add(room);
            state.browserSearchApplied = term;
            state.browserSearchDueAt = -1f;
            controls.FilterRebuilt(host);
        }

        private static string BrowserDifficultyText(RoomBrowserNative host, SteamRoomListing room)
        {
            return string.IsNullOrEmpty(room.DifficultyCode) ? RoomBrowserNative.Text("Unknown", "未知")
                : host.Difficulty((byte)(room.DifficultyCode[0] - '0'));
        }

        private static string BrowserModeText(SteamRoomListing room)
        {
            if (room == null || string.IsNullOrEmpty(room.Mode)) return "";
            return room.Mode == "standard"
                ? RoomBrowserNative.Text("STD", "标准")
                : SteamRoster.FitDisplayWidth(room.Mode, 8);
        }

        private static string BrowserRefreshNote(RoomBrowserNative host)
        {
            if (host.CompletedAt < 0f || host.CompletedClock.Length == 0) return "";
            return RoomBrowserNative.Text("  refreshed ", "  上次刷新 ") + host.CompletedClock
                + (host.Stale ? RoomBrowserNative.Text(" (may be out of date)", "（可能已过期）") : "");
        }

        internal static void UpdateBrowser(RoomBrowserNative host)
        {
            BrowserControlsManager controls = host.Controls;
            RoomBrowserDisplay state = host.Display;
            if (controls.Search == null) return;
            RefreshBrowserFilter(host, controls, state);
            bool english = RoomBrowserNative.English;
            bool repair = host.NeedsRepair;
            state.browserColumnTitles[0].Text = RoomBrowserNative.Text("ROOM", "房间");
            state.browserColumnTitles[1].Text = RoomBrowserNative.Text("SLOTS", "人数");
            state.browserColumnTitles[2].Text = english ? "EST. PING" : "预测延迟";
            state.browserColumnTitles[3].Text = RoomBrowserNative.Text("VERSION", "版本");
            state.browserColumnTitles[4].Text = RoomBrowserNative.Text("STATUS", "状态");
            state.browserDetailTitle.Text = RoomBrowserNative.Text("ROOM DETAILS", "房间详情");
            controls.Distance.Text = host.Nearby
                ? RoomBrowserNative.Text("Scope: Nearby", "范围：附近")
                : RoomBrowserNative.Text("Scope: Global", "范围：全球");
            state.browserSelection.IsVisible = false;
            for (int i = 0; i < host.RoomRows.Length; i++)
            {
                int index = controls.Page * BrowserRowsPerPage + i;
                dfButton row = host.RoomRows[i];
                bool visible = !repair && i < BrowserRowsPerPage && index < state.browserFiltered.Count;
                row.IsVisible = visible;
                controls.IconAt(i).IsVisible = visible;
                // 最后一行的分隔线正好落在列表框下沿，让框线自己收尾。
                state.browserRowLines[i].IsVisible = visible && i < BrowserRowsPerPage - 1;
                for (int col = 0; col < 6; col++) state.browserCells[i, col].IsVisible = visible;
                if (!visible) continue;
                SteamRoomListing room = state.browserFiltered[index];
                row.IsEnabled = true; // Disabled rooms can still be inspected.
                row.Text = "";
                // 行底色：默认 Surface、悬停 SurfaceHover（见 LobbyButtonKind.Row）、选中 SurfaceRaised + 黄铜竖条；
                // 进不去的房间（满员 / 版本不符）用 Disabled 底，仍可点开看详情。
                row.NormalBackgroundColor = !room.Joinable ? UiTheme.Disabled
                    : room.Id == state.browserSelectedId ? UiTheme.SurfaceRaised : UiTheme.Surface;
                state.browserCells[i, 0].Text = RoomBrowserNative.Fit(state.browserCells[i, 0], room.Name);
                state.browserCells[i, 1].Text = RoomBrowserNative.Fit(state.browserCells[i, 1],
                    BrowserDifficultyText(host, room) + RoomBrowserNative.Text(" · Host: ", " · 房主：") + room.Host);
                state.browserCells[i, 2].Text = room.Members + " / " + room.Capacity;
                state.browserCells[i, 3].Text = RoomBrowserNative.Fit(state.browserCells[i, 3], room.PingText(english));
                state.browserCells[i, 4].Text = room.Compatible ? (english ? "Match" : "一致") : (english ? "Mismatch" : "不兼容");
                state.browserCells[i, 5].Text = room.Joinable ? RoomBrowserNative.Text("Waiting", "等待中")
                    : room.Members >= room.Capacity ? RoomBrowserNative.Text("Full", "已满员") : RoomBrowserNative.Text("Closed", "不可加入");
                // 房名奶白、副行 Muted；「一致 / 等待中」是成功态用薄荷绿，「不兼容」是失败态用绯红。
                state.browserCells[i, 0].Color = room.Joinable ? UiTheme.Ink : UiTheme.Muted;
                state.browserCells[i, 1].Color = UiTheme.Muted;
                state.browserCells[i, 2].Color = room.Compatible ? UiTheme.Ink : UiTheme.Muted;
                state.browserCells[i, 3].Color = room.Compatible ? UiTheme.Ink : UiTheme.Muted;
                state.browserCells[i, 4].Color = room.Compatible ? UiTheme.Mint : UiTheme.Crimson;
                state.browserCells[i, 5].Color = room.Joinable ? UiTheme.Mint : UiTheme.Muted;
                if (room.Id == state.browserSelectedId)
                {
                    state.browserSelection.IsVisible = true;
                    state.browserSelection.RelativePosition = row.RelativePosition;
                    state.browserSelection.Size = new Vector2(3 * host.PanelScale, row.Height);
                }
                Texture2D icon = host.Sprite(room.Joinable
                    ? host.Friends ? "browser_friends" : "browser_public"
                    : room.Compatible ? "browser_full" : "browser_version");
                controls.IconAt(i).Texture = icon != null ? icon : Texture2D.whiteTexture;
                controls.IconAt(i).Color = icon != null ? Color.white : (Color)UiTheme.Faint;
            }
            SteamRoomListing selected = SelectedBrowserRoom(state);
            int busyFrame = host.Busy ? (((int)(RoomBrowserNative.Now * 8f)) & 3) : 0;
            Texture2D stateIcon = host.Sprite(selected != null
                ? (selected.Joinable ? "browser_join" : "browser_full")
                : host.Busy ? "browser_busy_" + busyFrame
                : !string.IsNullOrEmpty(host.Error) ? "browser_stamp_error" : "browser_stamp_empty");
            controls.StateIcon.Texture = stateIcon != null ? stateIcon : Texture2D.whiteTexture;
            controls.StateIcon.Color = stateIcon != null ? Color.white : (Color)UiTheme.Faint;
            controls.StateIcon.IsVisible = state.browserFiltered.Count == 0 && !repair;
            state.browserEmptyLabel.IsVisible = repair || state.browserFiltered.Count == 0;
            state.browserEmptyLabel.Text = repair ? host.AvailabilityDetail()
                : host.Busy ? RoomBrowserNative.Text("Searching rooms...", "正在查询房间...")
                : !string.IsNullOrEmpty(host.Error) ? RoomBrowserNative.Text("Room search failed", "房间查询失败")
                : RoomBrowserNative.Text("No matching rooms found", "暂无符合条件的房间");
            controls.Details.Text = selected == null ? RoomBrowserNative.Text("No room selected", "未选择房间")
                : RoomBrowserNative.Fit(controls.Details, selected.Name) + "\n"
                    + RoomBrowserNative.Text("Difficulty  ", "难度  ") + BrowserDifficultyText(host, selected) + "\n"
                    + RoomBrowserNative.Text("Host     ", "房主  ") + SteamRoster.FitDisplayWidth(selected.Host, 18) + "\n"
                    + RoomBrowserNative.Text("Players  ", "人数  ") + selected.Members + " / " + selected.Capacity + "\n"
                    + RoomBrowserNative.Text("Mode     ", "模式  ") + BrowserModeText(selected) + "\n"
                    + (english ? "Predicted ping: " : "预测延迟：") + selected.PingText(english) + "\n"
                    + RoomBrowserNative.VersionText(selected, english);
            controls.Join.IsEnabled = CanVerifyRoom(host, selected);
            controls.Join.Text = host.Validating ? RoomBrowserNative.Text("VERIFYING...", "验证房间...") : RoomBrowserNative.Text("JOIN SELECTED", "加入房间");
            controls.Previous.Text = "<";
            controls.Next.Text = ">";
            controls.Previous.IsEnabled = controls.Page > 0;
            controls.Next.IsEnabled = (controls.Page + 1) * BrowserRowsPerPage < state.browserFiltered.Count;
            state.browserPageLabel.Text = state.browserFiltered.Count == 0 ? "0 / 0"
                : (controls.Page * BrowserRowsPerPage + 1) + " - "
                    + Math.Min((controls.Page + 1) * BrowserRowsPerPage, state.browserFiltered.Count)
                    + " / " + state.browserFiltered.Count;
            string note = BrowserRefreshNote(host);
            host.Status.Text = repair ? (english ? "Steam Sockets unavailable" : "Steam Sockets 不可用")
                : (host.Busy ? RoomBrowserNative.Text("SEARCHING ROOMS...", "正在查询房间…")
                : !string.IsNullOrEmpty(host.Error) ? host.Error
                : state.browserFiltered.Count == 0 ? RoomBrowserNative.Text("NO ROOMS MATCH.", "没有符合条件的房间。")
                : state.browserFiltered.Count + RoomBrowserNative.Text(" RESULTS IN THIS SEARCH", " 条本次查询结果")) + note;
        }

        internal static void SelectBrowserRow(BrowserControlsManager controls, RoomBrowserDisplay state, int visibleIndex)
        {
            int index = controls.Page * BrowserRowsPerPage + visibleIndex;
            if (index >= 0 && index < state.browserFiltered.Count) state.browserSelectedId = state.browserFiltered[index].Id;
        }

        internal static void ClearBrowserPresentation(RoomBrowserDisplay state)
        {
            state.browserColumnTitles = null;
            state.browserCells = null;
            state.browserDetailTitle = state.browserPageLabel = state.browserEmptyLabel = null;
            state.browserSelection = null;
            state.browserRowLines = null;
        }
    }
}
