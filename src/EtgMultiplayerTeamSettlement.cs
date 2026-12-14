// 最终结算页（四人团队结算，IMGUI）。2026-10-27 按统一主题「黄铜与暗紫」重新设计
// （src/EtgMultiplayerUiTheme.cs）：顶栏标题 + 三枚摘要格；每人一张卡（槽位色顶条、带框头像、
// 名字/角色/击杀、六项数据逐行，本队最高值用亮黄铜标出）；底栏状态点与房主的「返回集结前厅」。
// 数据全部来自 SettlementViewModel（冻结账），这里只管排版；全灭时原生结算页优先（见 DrawSettlement）。
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // 只有「越高越好」的四项标本队最高：造成伤害 / 对首领伤害 / 击杀魔物 / 救援次数。
        // 承受伤害与倒地次数的最大值不是荣誉，不标。顺序与 BuildCardStats 的六格一致。
        private static readonly bool[] SettlementHighlightStat = { true, false, true, true, false, true };
        private readonly double[] settlementBest = new double[6];

        private static int SettlementPx(float pixels, float scale)
        {
            return Mathf.Max(9, Mathf.RoundToInt(pixels * scale));
        }

        // 1280x720 设计坐标 -> 屏幕坐标（PanelLayoutScale 等比缩放并居中）。
        private static Rect SettlementRect(Vector2 origin, float scale, float x, float y, float w, float h)
        {
            return new Rect(origin.x + x * scale, origin.y + y * scale, w * scale, h * scale);
        }

        // Stats snapshots intentionally contain all reserved slots. An empty record is
        // not a participant; keep disconnected identities, but don't render vacant P3/P4.
        private bool TeamSettlementParticipant(SettlementViewRow row)
        {
            if (row == null) return false;
            PlayerRunStats stats = RowStatsOf(row);
            return row.present || (stats != null && stats.participantId != System.Guid.Empty);
        }

        private void DrawTeamSettlement(SettlementViewModel view)
        {
            if (view == null) return;
            UnityEngine.Cursor.visible = true;
            UnityEngine.Cursor.lockState = UnityEngine.CursorLockMode.None;
            float s = PanelLayoutScale(new Vector2(Screen.width, Screen.height));
            Vector2 o = new Vector2((Screen.width - 1280f * s) / 2f, (Screen.height - 720f * s) / 2f);
            bool coopPastDuel = settlementReason == 3;
            bool victory = !coopPastDuel && (settlementReason == 2 || victorySettlementRequested);
            Color before = GUI.color;

            // 整屏底：暗紫竖向渐变；顶栏与底栏各压一道黄铜线。
            UiTheme.VerticalGradient(new Rect(0f, 0f, Screen.width, Screen.height),
                new Color32(31, 23, 42, 255), UiTheme.Backdrop, 24);
            float line = Mathf.Max(1f, Mathf.Round(2f * s));
            float bandTop = o.y + 118f * s, bandBottom = o.y + 632f * s;
            UiTheme.Fill(new Rect(0f, 0f, Screen.width, bandTop), UiTheme.WithAlpha(UiTheme.Band, 0.92f));
            UiTheme.Fill(new Rect(0f, bandTop, Screen.width, line), UiTheme.WithAlpha(UiTheme.Brass, 0.55f));
            UiTheme.Fill(new Rect(0f, bandBottom, Screen.width, Screen.height - bandBottom),
                UiTheme.WithAlpha(UiTheme.Band, 0.92f));
            UiTheme.Fill(new Rect(0f, bandBottom, Screen.width, line), UiTheme.WithAlpha(UiTheme.Brass, 0.55f));

            // 标题：胜利亮黄铜、其余奶白；左侧语义色竖条（胜利黄铜 / 结束红）。
            UiTheme.Fill(SettlementRect(o, s, 36, 30, 6, 58), victory ? UiTheme.BrassBright : UiTheme.Crimson);
            UiTheme.ShadowedLabel(SettlementRect(o, s, 56, 24, 620, 46),
                coopPastDuel ? MenuText("CULTIST DUEL ENDED", "邪教徒决斗结束") : victory ? MenuText("GUNGEON CLEARED", "地牢已破") : MenuText("RUN ENDED", "本局结束"),
                SettlementPx(34, s), victory ? UiTheme.BrassBright : UiTheme.Ink, TextAnchor.MiddleLeft, true, s);
            string subtitle = coopPastDuel
                ? (coopPastDuelWinner >= 0
                    ? MenuText("WINNER P", "冠军 P") + (coopPastDuelWinner + 1) : MenuText("NO WINNER", "无冠军"))
                : MenuText("ENTER THE GUNGEON  ·  CO-OP SUMMARY", "ENTER THE GUNGEON  ·  四人联机结算");
            UiTheme.Label(SettlementRect(o, s, 58, 70, 620, 22), subtitle,
                SettlementPx(13, s), UiTheme.Muted, TextAnchor.MiddleLeft, false);
            if (settlementFinalized)
            {
                if (view.difficultyBadge == null)
                    view.difficultyBadge = DifficultySettlementFormat.FormatSettlementBadge(
                        FrozenDifficultyPresetId, FrozenDifficultyModesMask, UiLanguageIsChinese());
                UiTheme.Label(SettlementRect(o, s, 58, 92, 536, 22), view.difficultyBadge,
                    SettlementPx(14, s), UiTheme.BrassBright, TextAnchor.MiddleLeft, false);
            }

            DrawSettlementSummary(SettlementRect(o, s, 790, 26, 140, 62), MenuText("Team Damage", "团队伤害"), view.summaryDamage, s);
            DrawSettlementSummary(SettlementRect(o, s, 942, 26, 140, 62), MenuText("Time", "用时"), view.summaryDuration, s);
            DrawSettlementSummary(SettlementRect(o, s, 1094, 26, 150, 62), MenuText("Bosses", "击败首领"), view.summaryBosses, s);
            if (!string.IsNullOrEmpty(view.detailLine))
                UiTheme.Label(SettlementRect(o, s, 600, 94, 644, 18), view.detailLine, SettlementPx(12, s),
                    UiTheme.Faint, TextAnchor.MiddleRight, false);

            int count = 0;
            for (int i = 0; i < view.rows.Count; i++)
                if (TeamSettlementParticipant(view.rows[i])) count++;
            count = Mathf.Max(1, count);
            PrepareSettlementItemIcons();
            ComputeSettlementBest(view, count);
            const float gap = 20f;
            float cardW = Mathf.Min(300f, (1208f - (count - 1) * gap) / count);
            float startX = 36f + (1208f - (count * cardW + (count - 1) * gap)) / 2f;
            int displayIndex = 0;
            for (int i = 0; i < view.rows.Count; i++)
            {
                SettlementViewRow row = view.rows[i];
                if (!TeamSettlementParticipant(row)) continue;
                DrawSettlementPlayerCard(row, startX + displayIndex * (cardW + gap), 140f, cardW, 470f, s, o);
                displayIndex++;
                settlementCardsDrawn++;
            }

            string status = !settlementFinalized ? MenuText("Syncing run data...", "正在同步本局数据")
                : IsClient ? MenuText("Waiting for host to return to foyer", "等待房主返回集结前厅") : MenuText("Party connected", "队伍保持连接");
            Color32 dot = !settlementFinalized ? UiTheme.Sky : IsClient ? UiTheme.Brass : UiTheme.Mint;
            UiTheme.Fill(SettlementRect(o, s, 38, 670, 10, 10), dot);
            UiTheme.Label(SettlementRect(o, s, 58, 656, 660, 38), status, SettlementPx(15, s),
                UiTheme.Muted, TextAnchor.MiddleLeft, false);
            if (IsClient)
            {
                if (UiTheme.Button(SettlementRect(o, s, 1004, 650, 240, 50), MenuText("Leave Room", "退出房间"),
                        SettlementPx(17, s), true, UiButtonKind.Secondary))
                    LeaveMultiplayerToMainMenu();
            }
            else
            {
                if (UiTheme.Button(SettlementRect(o, s, 744, 650, 240, 50), MenuText("Disband Room", "解散房间"),
                        SettlementPx(17, s), true, UiButtonKind.Danger))
                    LeaveMultiplayerToMainMenu();
                if (UiTheme.Button(SettlementRect(o, s, 1004, 650, 240, 50), MenuText("Return to Foyer", "返回集结前厅"),
                        SettlementPx(17, s), settlementFinalized, UiButtonKind.Primary))
                    RestartToFoyer();
            }
            GUI.color = before;
            settlementCardReport = "cards=" + displayIndex + " style=brass-plum size=" + Screen.width + "x" + Screen.height;
        }

        private static void DrawSettlementSummary(Rect rect, string caption, string value, float s)
        {
            UiTheme.Panel(rect, UiTheme.SurfaceRaised, UiTheme.Border, s);
            UiTheme.Label(new Rect(rect.x, rect.y + 7f * s, rect.width, 16f * s), caption,
                SettlementPx(12, s), UiTheme.Muted, TextAnchor.MiddleCenter, false);
            UiTheme.Label(new Rect(rect.x, rect.y + 25f * s, rect.width, 30f * s), value,
                SettlementPx(22, s), UiTheme.Ink, TextAnchor.MiddleCenter, true);
        }

        // 本队每项最高值（仅「越高越好」的格、且至少两名参战者时才有意义）；NaN = 这一格不标。
        private void ComputeSettlementBest(SettlementViewModel view, int participants)
        {
            for (int n = 0; n < settlementBest.Length; n++) settlementBest[n] = double.NaN;
            if (participants < 2) return;
            for (int i = 0; i < view.rows.Count; i++)
            {
                SettlementViewRow row = view.rows[i];
                if (!TeamSettlementParticipant(row)) continue;
                for (int n = 0; n < row.statNumbers.Count && n < settlementBest.Length; n++)
                {
                    double value = row.statNumbers[n];
                    if (!SettlementHighlightStat[n] || double.IsNaN(value) || value <= 0d) continue;
                    if (double.IsNaN(settlementBest[n]) || value > settlementBest[n]) settlementBest[n] = value;
                }
            }
        }

        private void DrawSettlementPlayerCard(SettlementViewRow row, float x, float y, float w, float h,
            float s, Vector2 o)
        {
            bool self = row.slot == mySlot;
            bool offline = !row.present;
            Color slot = SlotColor(row.slot);
            UiTheme.Panel(SettlementRect(o, s, x, y, w, h), offline ? UiTheme.Surface : UiTheme.SurfaceRaised,
                self ? UiTheme.Brass : UiTheme.Border, s);
            UiTheme.Fill(SettlementRect(o, s, x + 4, y + 4, w - 8, 4), UiTheme.WithAlpha(slot, offline ? 0.4f : 1f));

            UiTheme.Chip(SettlementRect(o, s, x + 14, y + 16, 34, 20), "P" + (row.slot + 1), SettlementPx(12, s),
                UiTheme.WithAlpha(slot, offline ? 0.5f : 1f), UiTheme.Backdrop);
            if (self)
                UiTheme.Chip(SettlementRect(o, s, x + 52, y + 16, 36, 20), MenuText("YOU", "你"), SettlementPx(12, s),
                    UiTheme.Brass, UiTheme.Backdrop);
            if (offline)
                UiTheme.Chip(SettlementRect(o, s, x + w - 70, y + 16, 56, 20), MenuText("OFFLINE", "离线"), SettlementPx(12, s),
                    UiTheme.CrimsonDeep, UiTheme.Ink);

            // 头像：暗底 + 槽位色描边，离线时整体压暗。
            Rect frame = SettlementRect(o, s, x + (w - 92) / 2, y + 40, 92, 92);
            UiTheme.Fill(frame, UiTheme.Backdrop);
            UiTheme.Frame(frame, UiTheme.WithAlpha(slot, offline ? 0.4f : 0.85f), Mathf.Round(2f * s));
            DrawCardPortrait(row, SettlementRect(o, s, x + (w - 92) / 2 + 4, y + 44, 84, 84));
            if (offline) UiTheme.Fill(frame, UiTheme.WithAlpha(UiTheme.Backdrop, 0.45f));

            UiTheme.Label(SettlementRect(o, s, x + 12, y + 138, w - 24, 26), row.label, SettlementPx(19, s),
                offline ? UiTheme.Muted : self ? UiTheme.BrassBright : UiTheme.Ink, TextAnchor.MiddleCenter, true);
            PlayerRunStats stats = RowStatsOf(row);
            string character = stats == null || stats.character == 255 ? "" : ShortNameOf((byte)stats.character);
            UiTheme.Label(SettlementRect(o, s, x + 12, y + 164, w - 24, 18),
                character.Length > 0 ? character + "  ·  " + row.badge : row.badge,
                SettlementPx(13, s), UiTheme.Muted, TextAnchor.MiddleCenter, false);
            UiTheme.Fill(SettlementRect(o, s, x + 16, y + 188, w - 32, 1), UiTheme.Line);

            float inner = w - 36;
            for (int n = 0; n < row.statLabels.Count && n < 6; n++)
            {
                float ry = y + 194 + n * 30;
                if (n % 2 == 1) UiTheme.Fill(SettlementRect(o, s, x + 8, ry, w - 16, 30), UiTheme.WithAlpha(UiTheme.Backdrop, 0.35f));
                bool best = n < row.statNumbers.Count && !double.IsNaN(settlementBest[n])
                    && !double.IsNaN(row.statNumbers[n]) && row.statNumbers[n] >= settlementBest[n];
                if (best) UiTheme.Fill(SettlementRect(o, s, x + 8, ry + 7, 3, 16), UiTheme.Brass);
                UiTheme.Label(SettlementRect(o, s, x + 18, ry, inner * 0.6f, 30), row.statLabels[n],
                    SettlementPx(13, s), UiTheme.Muted, TextAnchor.MiddleLeft, false);
                UiTheme.Label(SettlementRect(o, s, x + 18 + inner * 0.4f, ry, inner * 0.6f, 30), row.statValues[n],
                    SettlementPx(17, s), best ? UiTheme.BrassBright : UiTheme.Ink, TextAnchor.MiddleRight, true);
            }

            DrawSettlementCardItems(row, x + 12, y + 380, w - 24, 48, s, o);

            string foot;
            if (row.hasResources)
            {
                foot = "";
                if (row.healthLine.Length > 0) foot += MenuText("HP ", "生命 ") + row.healthLine + "  ";
                if (row.armorLine.Length > 0) foot += MenuText("Armor ", "护甲 ") + row.armorLine + "  ";
                if (row.keysLine.Length > 0) foot += MenuText("Keys ", "钥匙 ") + row.keysLine + "  ";
                if (row.currencyLine.Length > 0) foot += MenuText("Shells ", "金币 ") + row.currencyLine + "  ";
                if (row.blanksLine.Length > 0) foot += MenuText("Blanks ", "空白弹 ") + row.blanksLine;
            }
            else foot = MenuText("Active ", "参战 ") + row.participation;
            UiTheme.Label(SettlementRect(o, s, x + 12, y + h - 30, w - 24, 22), foot.Trim(), SettlementPx(12, s),
                UiTheme.Faint, TextAnchor.MiddleCenter, false);
        }

        private void DrawSettlementCardItems(SettlementViewRow row, float x, float y, float w, float h,
            float s, Vector2 o)
        {
            Rect box = SettlementRect(o, s, x, y, w, h);
            UiTheme.Fill(box, UiTheme.WithAlpha(UiTheme.Backdrop, 0.55f));
            UiTheme.Frame(box, UiTheme.Line, Mathf.Max(1f, Mathf.Round(s)));
            if (row == null || row.items == null || row.items.Count == 0)
            {
                UiTheme.Label(box, MenuText("No gear recorded", "无装备记录"), SettlementPx(11, s),
                    UiTheme.Faint, TextAnchor.MiddleCenter, false);
                return;
            }
            const float cellSize = 28f;
            const float gap = 4f;
            int maxIcons = Mathf.Max(1, Mathf.FloorToInt((w - 12f + gap) / (cellSize + gap)));
            bool overflow = row.items.Count > maxIcons;
            int shown = overflow ? Mathf.Max(1, maxIcons - 1) : row.items.Count;
            int slotsToDraw = shown + (overflow ? 1 : 0);
            float totalW = slotsToDraw * cellSize + Mathf.Max(0, slotsToDraw - 1) * gap;
            float startX = x + (w - totalW) * 0.5f;
            float iconY = y + (h - cellSize) * 0.5f;
            Color before = GUI.color;
            for (int i = 0; i < shown; i++)
            {
                int pickupId = row.items[i];
                Rect cellRect = SettlementRect(o, s, startX + i * (cellSize + gap), iconY, cellSize, cellSize);
                UiTheme.Fill(cellRect, UiTheme.Surface);
                UiTheme.Frame(cellRect, UiTheme.WithAlpha(UiTheme.Border, 0.7f), Mathf.Max(1f, Mathf.Round(s)));
                SettlementIcon icon;
                if (!settlementRuntimeWeaponIcons.TryGetValue(pickupId, out icon) || icon == null || icon.texture == null)
                    settlementIcons.TryGetValue(pickupId, out icon);
                if (icon != null && icon.texture != null)
                {
                    Rect innerRect = new Rect(cellRect.x + 2f * s, cellRect.y + 2f * s,
                        cellRect.width - 4f * s, cellRect.height - 4f * s);
                    float aspect = icon.aspect > 0.01f ? icon.aspect : 1f;
                    if (aspect > 1f)
                    {
                        float nh = innerRect.height / aspect;
                        innerRect.y += (innerRect.height - nh) * 0.5f;
                        innerRect.height = nh;
                    }
                    else if (aspect < 1f)
                    {
                        float nw = innerRect.width * aspect;
                        innerRect.x += (innerRect.width - nw) * 0.5f;
                        innerRect.width = nw;
                    }
                    GUI.color = Color.white;
                    try { GUI.DrawTextureWithTexCoords(innerRect, icon.texture, icon.uv, true); }
                    catch (System.Exception) { }
                    GUI.color = before;
                }
            }
            if (overflow)
            {
                Rect moreRect = SettlementRect(o, s, startX + shown * (cellSize + gap), iconY, cellSize, cellSize);
                UiTheme.Chip(moreRect, "+" + (row.items.Count - shown), SettlementPx(11, s),
                    UiTheme.BrassDeep, UiTheme.BrassBright);
            }
            GUI.color = before;
        }
    }
}
