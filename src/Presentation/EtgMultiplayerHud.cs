using UnityEngine;

namespace EtgMultiplayer
{
    internal static class TeamHudPresentation
    {
        internal sealed class HudState
        {
            internal float hudScale = -1f;
            internal GUIStyle teamNameStyle, teamValueStyle;
            internal readonly TeamHudRowText[] teamRowText = new TeamHudRowText[EtgMultiplayerPlugin.MaxPeers + 1];
            // 用户需求（2026-09-21）：队伍列表里"名字后面"那一列的延迟样式（同字号，左对齐）。
            internal GUIStyle teamLatencyStyle;
            internal byte teamBadgePreset;
            internal int teamBadgeCount;
            internal bool teamBadgeChinese;
            internal string teamBadgeText;
            // 用户需求（2026-09-22）：证明四端显示的是**同一份** Host 权威数据。有界输出：每 5s 一行。
            internal readonly float[] pingRowProbe = new float[4] { -1f, -1f, -1f, -1f };
            internal readonly string[] pingRowText = new string[4];
            internal float nextPingProbeAt;
        }

        internal sealed class TeamVitalsLayoutCore
        {
            private float teamVitalsBottom;
            private int pingVisibleMask;

            internal float Bottom { get { return teamVitalsBottom; } }
            internal int VisiblePingMask { get { return pingVisibleMask; } }

            internal void ClearPanel()
            {
                teamVitalsBottom = 0f;
                pingVisibleMask = 0;
            }

            internal void MarkPingRowVisible(int slot)
            {
                pingVisibleMask |= 1 << slot;
            }

            internal void PublishPanelBottom(bool occupiesLeftTopColumn, float heightInViewport)
            {
                teamVitalsBottom = occupiesLeftTopColumn ? Mathf.Max(0f, heightInViewport) : 0f;
            }
        }

        internal static Rect CameraHudRect(Rect source, bool normalized, int width, int height)
        {
            if (normalized)
            {
                float xMin = Mathf.Clamp01(source.xMin);
                float yMin = Mathf.Clamp01(source.yMin);
                float xMax = Mathf.Clamp01(source.xMax);
                float yMax = Mathf.Clamp01(source.yMax);
                if (xMax > xMin && yMax > yMin)
                    return new Rect(xMin * width, (1f - yMax) * height,
                        (xMax - xMin) * width, (yMax - yMin) * height);
            }
            else if (source.width > 0f && source.height > 0f)
                return new Rect(source.x, height - source.yMax, source.width, source.height);
            return new Rect(0f, 0f, width, height);
        }

        internal static bool ViewportToHud(Rect rect, Vector3 viewport, out Vector2 hud)
        {
            hud = Vector2.zero;
            if (rect.width <= 0f || rect.height <= 0f) return false;
            hud = new Vector2(rect.x + viewport.x * rect.width,
                rect.y + (1f - viewport.y) * rect.height);
            return true;
        }

        internal static void IncludeNativeHudBottom(Rect rect, Rect column, ref float bottom)
        {
            if (rect.width <= 1f || rect.height <= 1f || !rect.Overlaps(column)) return;
            bottom = Mathf.Max(bottom, rect.yMax);
        }

        // 用户需求（2026-09-21）：延迟列占掉名字右侧空间后，名字要按可用宽度收紧（队伍血条传 9）。
        internal static string FitHudLabel(string name, int maxChars)
        {
            if (string.IsNullOrEmpty(name)) return name;
            if (name.Length <= maxChars) return name;
            if (maxChars > 0 && char.IsHighSurrogate(name[maxChars - 1])
                && char.IsLowSurrogate(name[maxChars])) maxChars--;
            return name.Substring(0, maxChars) + "…";
        }

        // One color per player slot, used by the team HUD in the top-left
        // corner and by the small marker above each teammate's head, so a
        // player can be matched between the two at a glance.  Slots 1-3 keep
        // the ghost colors the mod already used for remote bodies; slot 0 (the
        // host / P1) gets green, which no ghost ever wears.
        internal static Color SlotColor(int slot)
        {
            switch (slot)
            {
                case 1: return new Color(0.40f, 0.90f, 1.00f);  // P2 cyan
                case 2: return new Color(1.00f, 0.85f, 0.30f);  // P3 yellow
                case 3: return new Color(1.00f, 0.45f, 0.70f);  // P4 pink
                default: return new Color(0.50f, 0.95f, 0.45f); // P1 green
            }
        }

        // 分辨率自适应（用户要求 2026-09-20）：左上角队伍血条/提示这套 HUD 原来是**写死的像素**
        // （12/76/6/90/48…、fontSize 12/11），在 720p 上挤成一团、在 4K 上小到看不清。
        // 统一按屏幕高度相对 1080p 缩放，并**只放大不缩小**（钳制在 [1, 2.25]：1080p 及以下保持原样，避免小分辨率把 HUD 缩到看不清）：既保住 1080p 的原始观感，
        // 又不让极端分辨率把 HUD 放大到遮住游戏。
        internal static float HudScale(HudState hudState, int height)
        {
            float wanted = Mathf.Clamp(height / 1080f, 1f, 2.25f);
            if (Mathf.Abs(wanted - hudState.hudScale) > 0.001f)
            {
                hudState.hudScale = wanted;
                hudState.teamNameStyle = null;   // 字体大小变了，样式必须重建
                hudState.teamLatencyStyle = null;
            }
            return Mathf.Clamp(hudState.hudScale, 1f, 2.25f);
        }

        internal static string PingText(float value)
        {
            return value < 0f ? "--" : Mathf.RoundToInt(value) + "ms";
        }

        private static bool RowLive(EtgMultiplayerPlugin.TeamHudPort view, int slot)
        {
            return view.IsClient
                ? (view.LocalSlot > 0 && (slot == view.LocalSlot || view.HasRemote(slot)))
                : (slot == 0 || view.HasRemote(slot));
        }

        internal static void DrawTeamVitals(EtgMultiplayerPlugin.TeamHudPort view)
        {
            TeamVitalsLayoutCore teamVitalsLayout = view.Layout;
            teamVitalsLayout.ClearPanel();
            if (!view.CanDraw()) return;
            HudState hudState = view.State;
            float scale = view.Scale;
            view.EnsureStyles();
            // Anchor to the gameplay viewport, not to the raw screen: a
            // window whose aspect does not match the render resolution is
            // letterboxed, and absolute coordinates would draw the team HUD
            // inside the black bars instead of over the game.
            Rect viewport = view.Viewport;
            int visibleRows = 0;
            for (int slot = 0; slot <= EtgMultiplayerPlugin.MaxPeers; slot++)
            {
                if (RowLive(view, slot) && view.HasVitals(slot)) visibleRows++;
            }
            if (visibleRows == 0) return;

            float margin = 12f * scale;
            float panelWidth = 160f * scale;
            float badgeHeight = view.LockedDifficulty ? 21f * scale : 0f;
            string blankCapText = view.BlankCapText;
            float blankCapHeight = string.IsNullOrEmpty(blankCapText) ? 0f : 19f * scale;
            float totalHeight = badgeHeight + blankCapHeight + visibleRows * 42f * scale;
            string dock = view.Dock;
            float offsetX = view.OffsetX * scale;
            float offsetY = view.OffsetY * scale;

            float baseX;
            float baseY;
            bool topRight = string.Equals(dock, "TopRight", System.StringComparison.OrdinalIgnoreCase);
            if (topRight)
            {
                baseX = viewport.xMax - margin - panelWidth;
                baseY = viewport.y + margin;
            }
            else if (string.Equals(dock, "BottomLeft", System.StringComparison.OrdinalIgnoreCase))
            {
                baseX = viewport.x + margin;
                baseY = viewport.yMax - margin - totalHeight;
            }
            else if (string.Equals(dock, "BottomRight", System.StringComparison.OrdinalIgnoreCase))
            {
                baseX = viewport.xMax - margin - panelWidth;
                baseY = viewport.yMax - margin - totalHeight;
            }
            else
            {
                baseX = viewport.x + margin;
                baseY = viewport.y + 108f * scale;
                // 分辨率自适应（用户 2026-09-21）：能量到原生血条就锚在它下面，量不到才用写死的 108。
                float nativeBottom;
                if (view.NativeHealthBottom(out nativeBottom))
                    baseY = nativeBottom + 6f * scale;
            }

            float maxStartX = Mathf.Max(viewport.x, viewport.xMax - panelWidth);
            float maxStartY = Mathf.Max(viewport.y, viewport.yMax - totalHeight);
            float startX = Mathf.Clamp(baseX + offsetX, viewport.x, maxStartX);
            float requestedY = baseY + offsetY;
            if (topRight)
            {
                // 时钟和版本角标用屏幕像素；按偏移、钳制后的实际横向位置避让，不再乘 HUD 缩放。
                float cornerLeft = view.ScreenWidth - HudCornerGeometry.HudClockLeftInset;
                if (view.TopRightBadge)
                    cornerLeft = Mathf.Min(cornerLeft, view.ScreenWidth - VersionBadge.VersionBadgeRightMargin - view.BadgeWidth);
                if (startX + panelWidth > cornerLeft && startX < view.ScreenWidth)
                {
                    float cornerBottom = HudCornerGeometry.HudClockTop + view.CornerShift
                        + HudCornerGeometry.HudClockHeight + HudCornerGeometry.HudBadgeGap + HudCornerGeometry.HudBadgeHeight;
                    requestedY = Mathf.Max(requestedY, cornerBottom + HudCornerGeometry.HudCornerGap);
                }
            }
            float y = Mathf.Clamp(requestedY, viewport.y, maxStartY);
            float startY = y;

            if (view.LockedDifficulty)
            {
                byte presetId = view.PresetId;
                int playerCount = view.ActivePlayerCount;
                bool chinese = view.Chinese;
                if (hudState.teamBadgeText == null || hudState.teamBadgePreset != presetId
                    || hudState.teamBadgeCount != playerCount || hudState.teamBadgeChinese != chinese)
                {
                    hudState.teamBadgePreset = presetId;
                    hudState.teamBadgeCount = playerCount;
                    hudState.teamBadgeChinese = chinese;
                    hudState.teamBadgeText = DifficultySettlementFormat.FormatPresetLabel(presetId, chinese)
                        + " · " + playerCount.ToString() + (chinese ? "人" : "P");
                }
                view.Label(new Rect(startX, y, panelWidth, badgeHeight), hudState.teamBadgeText, hudState.teamNameStyle);
                y += badgeHeight;
            }
            if (blankCapHeight > 0f)
            {
                view.Label(new Rect(startX, y, panelWidth, blankCapHeight), blankCapText, hudState.teamNameStyle);
                y += blankCapHeight;
            }

            for (int slot = 0; slot <= EtgMultiplayerPlugin.MaxPeers; slot++)
            {
                if (!RowLive(view, slot)) continue;
                float health, maximum, armor;
                if (!view.TryGetVitals(slot, out health, out maximum, out armor)) continue;
                bool connected = slot == view.LocalSlot || view.HasRemote(slot);
                // Preserve the colored slot prefix and the nine-character name budget on every seat.
                string label = hudState.teamRowText[slot].Label(view.SlotLabel(slot), view.DisplayName(slot));
                Color beforeRow = view.Ink;
                view.Ink = SlotColor(slot);
                view.Label(new Rect(startX, y, 100f * scale, 19f * scale), label, hudState.teamNameStyle);
                view.Ink = beforeRow;
                // 用户需求（2026-09-22，Host 权威）：B/C/D 只测"自己 ↔ 主机"的 RTT，主机把四端数值
                // **每 5s 广播一次**；四端一律显示主机广播的那份 ⇒ 数值来源一致。
                // 主机自己那一行没有"到主机"的链路，仍是 `--`；表里缺的槽位（未连接/超时）也是 `--`。
                // #361：主机也读自己**已发布**的那份表（发布时冻结的四个值），客户端读收到的同一份表；
                // 无表/未知/过期一律 `--`，不再回退到本端自己测的 RTT（那会让同一槽位在不同屏幕上不同源）。
                float latencyMs = view.DisplayedPingMs(slot);
                if (hudState.pingRowText[slot] == null || hudState.pingRowProbe[slot] != latencyMs)
                {
                    hudState.pingRowProbe[slot] = latencyMs;
                    hudState.pingRowText[slot] = PingText(latencyMs);
                }
                teamVitalsLayout.MarkPingRowVisible(slot);
                Color beforeLatency = view.Ink;
                view.Ink = latencyMs < 0f
                    ? new Color(0.65f, 0.65f, 0.65f)
                    : latencyMs > 300f ? new Color(1f, 0.45f, 0.4f)
                    : latencyMs > 150f ? new Color(1f, 0.85f, 0.35f)
                    : new Color(0.85f, 1f, 0.85f);
                view.Label(new Rect(startX + 100f * scale, y, 56f * scale, 19f * scale), hudState.pingRowText[slot], hudState.teamLatencyStyle);
                view.Ink = beforeLatency;
                y += 19f * scale;
                Color before = view.Ink;
                view.Ink = new Color(0.12f, 0.12f, 0.12f, 0.8f);
                view.Fill(new Rect(startX, y, 76f * scale, 6f * scale));
                view.Ink = connected ? new Color(0.9f, 0.2f, 0.24f) : Color.gray;
                view.Fill(new Rect(startX, y,
                    76f * Mathf.Clamp01(health / Mathf.Max(0.5f, maximum)) * scale, 6f * scale));
                view.Ink = before;
                string value = hudState.teamRowText[slot].Value(health, maximum, connected, view.IsCoopDown(slot));
                view.Label(new Rect(startX + 100f * scale, y - 6f * scale, 60f * scale, 18f * scale), value, hudState.teamValueStyle);
                view.Ink = new Color(0.28f, 0.78f, 0.96f);
                for (int shield = 0; shield < Mathf.Min(12, Mathf.CeilToInt(armor)); shield++)
                    view.Fill(new Rect(startX + shield * 6f * scale, y + 9f * scale, 4f * scale, 4f * scale));
                view.Ink = before;
                y += 23f * scale;
            }
            // 仅当队友栏实际绘制区域落入左侧掉落物信息卡所在列（且不在左下停靠、位于视口上半区）时，才让掉落物卡下移避让。
            bool occupiesLeftTopColumn = !string.Equals(dock, "BottomLeft", System.StringComparison.OrdinalIgnoreCase)
                && startX < viewport.x + 260f * scale
                && startY < viewport.y + viewport.height * 0.55f;
            teamVitalsLayout.PublishPanelBottom(occupiesLeftTopColumn, y - viewport.y);
            // #362：全部可见行取值之后再记一行，避免第一行触发限速日志时后几行还是上一帧的值。
            view.LogPingRows();
        }
    }
}
