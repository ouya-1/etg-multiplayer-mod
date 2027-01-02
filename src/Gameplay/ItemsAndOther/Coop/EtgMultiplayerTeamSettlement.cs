// 最终结算页（四人团队结算，IMGUI）。2026-10-27 按统一主题「黄铜与暗紫」重新设计
// （src/EtgMultiplayerUiTheme.cs）：顶栏标题 + 三枚摘要格；每人一张卡（槽位色顶条、带框头像、
// 名字/角色/击杀、六项数据逐行，本队最高值用亮黄铜标出）；底栏状态点与房主的「返回集结前厅」。
// 数据全部来自 SettlementViewModel（冻结账），这里只管排版；全灭时原生结算页优先（见 DrawSettlement）。
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class TeamSettlementRenderer
    {
        internal interface IRow
        {
            int Slot { get; }
            bool Present { get; }
            string Label { get; }
            string Badge { get; }
            bool HasResources { get; }
            string HealthLine { get; }
            string ArmorLine { get; }
            string KeysLine { get; }
            string CurrencyLine { get; }
            string BlanksLine { get; }
            string Participation { get; }
            int StatCount { get; }
            int NumberCount { get; }
            double Number(int n);
            string StatLabel(int n);
            string StatValue(int n);
            int ItemCount { get; }
            int Item(int n);
        }

        // The host owns the frozen view, character/icon lookups and menu actions.
        // Draw receives a value-type port, never the plugin or its mutable tables.
        internal interface IPage
        {
            int RowCount { get; }
            IRow RowAt(int index);
            System.Guid Identity(IRow row);
            string Character(IRow row);
            int LocalSlot { get; }
            bool Duel { get; }
            bool Victory { get; }
            int Winner { get; }
            bool Finalized { get; }
            bool Client { get; }
            string DifficultyBadge();
            string SummaryDamage { get; }
            string SummaryDuration { get; }
            string SummaryBosses { get; }
            string DetailLine { get; }
            float Scale(Vector2 screen);
            string Text(string english, string chinese);
            Color SlotColor(int slot);
            void PrepareIcons();
            void Portrait(IRow row, Rect area);
            void ItemIcon(int slot, int pickupId, Rect cellRect, float s, Color before);
            void CardDrawn();
            void Report(int displayIndex);
            void Leave();
            void Restart();
        }

        // 只有「越高越好」的四项标本队最高：造成伤害 / 对首领伤害 / 击杀魔物 / 救援次数。
        // 承受伤害与倒地次数的最大值不是荣誉，不标。顺序与 BuildCardStats 的六格一致。
        private static readonly bool[] SettlementHighlightStat = { true, false, true, true, false, true };
        private readonly double[] settlementBest = new double[6];
        private sealed class CardText
        {
            internal IRow row;
            internal string character, caption, healthPrefix, footer;
        }
        private readonly CardText[] cardText = new CardText[PlayerNamePresentation.SlotLabels.Length];

        internal static int SettlementPx(float pixels, float scale)
        {
            return Mathf.Max(9, Mathf.RoundToInt(pixels * scale));
        }

        // 1280x720 设计坐标 -> 屏幕坐标（PanelLayoutScale 等比缩放并居中）。
        internal static Rect SettlementRect(Vector2 origin, float scale, float x, float y, float w, float h)
        {
            return new Rect(origin.x + x * scale, origin.y + y * scale, w * scale, h * scale);
        }

        internal static Rect ScreenBand(float width, float y, float height, float scale)
        {
            // Width is already in screen pixels; only the vertical design units scale.
            return new Rect(0f, y * scale, width, height * scale);
        }

        // Stats snapshots intentionally contain all reserved slots. An empty record is
        // not a participant; keep disconnected identities, but don't render vacant P3/P4.
        private static bool TeamSettlementParticipant<T>(T view, IRow row) where T : IPage
        {
            return row != null && (row.Present || view.Identity(row) != System.Guid.Empty);
        }

        internal void DrawTeamSettlement<T>(T view) where T : IPage
        {
            UnityEngine.Cursor.visible = true;
            UnityEngine.Cursor.lockState = UnityEngine.CursorLockMode.None;
            float s = view.Scale(new Vector2(Screen.width, Screen.height));
            Vector2 o = new Vector2((Screen.width - 1280f * s) / 2f, (Screen.height - 720f * s) / 2f);
            bool coopPastDuel = view.Duel;
            bool victory = !coopPastDuel && view.Victory;
            Color before = GUI.color;

            // 整屏底：暗紫竖向渐变；顶栏与底栏各压一道黄铜线。
            UiTheme.VerticalGradient(new Rect(0f, 0f, Screen.width, Screen.height),
                new Color32(31, 23, 42, 255), UiTheme.Backdrop, 24);
            float line = Mathf.Max(1f, Mathf.Round(2f * s));
            float bandTop = o.y + 118f * s, bandBottom = o.y + 632f * s;
            UiTheme.Fill(new Rect(0f, 0f, Screen.width, bandTop), UiTheme.WithAlpha(UiTheme.Band, 0.92f));
            UiTheme.Fill(ScreenBand(Screen.width, bandTop, line, 1f), UiTheme.WithAlpha(UiTheme.Brass, 0.55f));
            UiTheme.Fill(new Rect(0f, bandBottom, Screen.width, Screen.height - bandBottom),
                UiTheme.WithAlpha(UiTheme.Band, 0.92f));
            UiTheme.Fill(ScreenBand(Screen.width, bandBottom, line, 1f), UiTheme.WithAlpha(UiTheme.Brass, 0.55f));

            // 标题：胜利亮黄铜、其余奶白；左侧语义色竖条（胜利黄铜 / 结束红）。
            UiTheme.Fill(SettlementRect(o, s, 36, 30, 6, 58), victory ? UiTheme.BrassBright : UiTheme.Crimson);
            UiTheme.ShadowedLabel(SettlementRect(o, s, 56, 24, 620, 46),
                coopPastDuel ? view.Text("CULTIST DUEL ENDED", "邪教徒决斗结束") : victory ? view.Text("GUNGEON CLEARED", "地牢已破") : view.Text("RUN ENDED", "本局结束"),
                SettlementPx(34, s), victory ? UiTheme.BrassBright : UiTheme.Ink, TextAnchor.MiddleLeft, true, s);
            string subtitle = coopPastDuel
                ? (view.Winner >= 0
                    ? view.Text("WINNER P", "冠军 P") + (view.Winner + 1) : view.Text("NO WINNER", "无冠军"))
                : view.Text("ENTER THE GUNGEON  ·  CO-OP SUMMARY", "ENTER THE GUNGEON  ·  四人联机结算");
            UiTheme.Label(SettlementRect(o, s, 58, 70, 620, 22), subtitle,
                SettlementPx(13, s), UiTheme.Muted, TextAnchor.MiddleLeft, false);
            if (view.Finalized)
            {
                UiTheme.Label(SettlementRect(o, s, 58, 92, 536, 22), view.DifficultyBadge(),
                    SettlementPx(14, s), UiTheme.BrassBright, TextAnchor.MiddleLeft, false);
            }

            DrawSettlementSummary(SettlementRect(o, s, 790, 26, 140, 62), view.Text("Team Damage", "团队伤害"), view.SummaryDamage, s);
            DrawSettlementSummary(SettlementRect(o, s, 942, 26, 140, 62), view.Text("Time", "用时"), view.SummaryDuration, s);
            DrawSettlementSummary(SettlementRect(o, s, 1094, 26, 150, 62), view.Text("Bosses", "击败首领"), view.SummaryBosses, s);
            if (!string.IsNullOrEmpty(view.DetailLine))
                UiTheme.Label(SettlementRect(o, s, 600, 94, 644, 18), view.DetailLine, SettlementPx(12, s),
                    UiTheme.Faint, TextAnchor.MiddleRight, false);

            int count = 0;
            for (int i = 0; i < view.RowCount; i++)
                if (TeamSettlementParticipant(view, view.RowAt(i))) count++;
            count = Mathf.Max(1, count);
            view.PrepareIcons();
            ComputeSettlementBest(view, count);
            const float gap = 20f;
            float cardW = Mathf.Min(300f, (1208f - (count - 1) * gap) / count);
            float startX = 36f + (1208f - (count * cardW + (count - 1) * gap)) / 2f;
            int displayIndex = 0;
            for (int i = 0; i < view.RowCount; i++)
            {
                IRow row = view.RowAt(i);
                if (!TeamSettlementParticipant(view, row)) continue;
                DrawSettlementPlayerCard(view, row, startX + displayIndex * (cardW + gap), 140f, cardW, 470f, s, o);
                displayIndex++;
                view.CardDrawn();
            }

            string status = !view.Finalized ? view.Text("Syncing run data...", "正在同步本局数据")
                : view.Client ? view.Text("Waiting for host to return to foyer", "等待房主返回集结前厅") : view.Text("Party connected", "队伍保持连接");
            Color32 dot = !view.Finalized ? UiTheme.Sky : view.Client ? UiTheme.Brass : UiTheme.Mint;
            UiTheme.Fill(SettlementRect(o, s, 38, 670, 10, 10), dot);
            UiTheme.Label(SettlementRect(o, s, 58, 656, 660, 38), status, SettlementPx(15, s),
                UiTheme.Muted, TextAnchor.MiddleLeft, false);
            if (view.Client)
            {
                if (UiTheme.Button(SettlementRect(o, s, 1004, 650, 240, 50), view.Text("Leave Room", "退出房间"),
                        SettlementPx(17, s), true, UiButtonKind.Secondary))
                    view.Leave();
            }
            else
            {
                if (UiTheme.Button(SettlementRect(o, s, 744, 650, 240, 50), view.Text("Disband Room", "解散房间"),
                        SettlementPx(17, s), true, UiButtonKind.Danger))
                    view.Leave();
                if (UiTheme.Button(SettlementRect(o, s, 1004, 650, 240, 50), view.Text("Return to Foyer", "返回集结前厅"),
                        SettlementPx(17, s), view.Finalized, UiButtonKind.Primary))
                    view.Restart();
            }
            GUI.color = before;
            view.Report(displayIndex);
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
        private void ComputeSettlementBest<T>(T view, int participants) where T : IPage
        {
            for (int n = 0; n < settlementBest.Length; n++) settlementBest[n] = double.NaN;
            if (participants < 2) return;
            for (int i = 0; i < view.RowCount; i++)
            {
                IRow row = view.RowAt(i);
                if (!TeamSettlementParticipant(view, row)) continue;
                for (int n = 0; n < row.NumberCount && n < settlementBest.Length; n++)
                {
                    double value = row.Number(n);
                    if (!SettlementHighlightStat[n] || double.IsNaN(value) || value <= 0d) continue;
                    if (double.IsNaN(settlementBest[n]) || value > settlementBest[n]) settlementBest[n] = value;
                }
            }
        }

        private bool IsBest(int n, double value)
        {
            return !double.IsNaN(settlementBest[n]) && !double.IsNaN(value) && value >= settlementBest[n];
        }

        private void DrawSettlementPlayerCard<T>(T view, IRow row, float x, float y, float w, float h,
            float s, Vector2 o) where T : IPage
        {
            bool self = row.Slot == view.LocalSlot;
            bool offline = !row.Present;
            Color slot = view.SlotColor(row.Slot);
            UiTheme.Panel(SettlementRect(o, s, x, y, w, h), offline ? UiTheme.Surface : UiTheme.SurfaceRaised,
                self ? UiTheme.Brass : UiTheme.Border, s);
            UiTheme.Fill(SettlementRect(o, s, x + 4, y + 4, w - 8, 4), UiTheme.WithAlpha(slot, offline ? 0.4f : 1f));

            UiTheme.Chip(SettlementRect(o, s, x + 14, y + 16, 34, 20), PlayerNamePresentation.SlotLabels[row.Slot], SettlementPx(12, s),
                UiTheme.WithAlpha(slot, offline ? 0.5f : 1f), UiTheme.Backdrop);
            if (self)
                UiTheme.Chip(SettlementRect(o, s, x + 52, y + 16, 36, 20), view.Text("YOU", "你"), SettlementPx(12, s),
                    UiTheme.Brass, UiTheme.Backdrop);
            if (offline)
                UiTheme.Chip(SettlementRect(o, s, x + w - 70, y + 16, 56, 20), view.Text("OFFLINE", "离线"), SettlementPx(12, s),
                    UiTheme.CrimsonDeep, UiTheme.Ink);

            // 头像：暗底 + 槽位色描边，离线时整体压暗。
            Rect frame = SettlementRect(o, s, x + (w - 92) / 2, y + 40, 92, 92);
            UiTheme.Fill(frame, UiTheme.Backdrop);
            UiTheme.Frame(frame, UiTheme.WithAlpha(slot, offline ? 0.4f : 0.85f), Mathf.Round(2f * s));
            view.Portrait(row, SettlementRect(o, s, x + (w - 92) / 2 + 4, y + 44, 84, 84));
            if (offline) UiTheme.Fill(frame, UiTheme.WithAlpha(UiTheme.Backdrop, 0.45f));

            UiTheme.Label(SettlementRect(o, s, x + 12, y + 138, w - 24, 26), row.Label, SettlementPx(19, s),
                offline ? UiTheme.Muted : self ? UiTheme.BrassBright : UiTheme.Ink, TextAnchor.MiddleCenter, true);
            string character = view.Character(row);
            CardText text = cardText[row.Slot];
            if (text == null || text.row != row) cardText[row.Slot] = text = new CardText { row = row };
            if (text.character != character)
            {
                text.character = character;
                text.caption = character.Length > 0 ? character + "  ·  " + row.Badge : row.Badge;
            }
            UiTheme.Label(SettlementRect(o, s, x + 12, y + 164, w - 24, 18), text.caption,
                SettlementPx(13, s), UiTheme.Muted, TextAnchor.MiddleCenter, false);
            UiTheme.Fill(SettlementRect(o, s, x + 16, y + 188, w - 32, 1), UiTheme.Line);

            float inner = w - 36;
            for (int n = 0; n < row.StatCount && n < 6; n++)
            {
                float ry = y + 194 + n * 30;
                if (n % 2 == 1) UiTheme.Fill(SettlementRect(o, s, x + 8, ry, w - 16, 30), UiTheme.WithAlpha(UiTheme.Backdrop, 0.35f));
                bool best = n < row.NumberCount && IsBest(n, row.Number(n));
                if (best) UiTheme.Fill(SettlementRect(o, s, x + 8, ry + 7, 3, 16), UiTheme.Brass);
                UiTheme.Label(SettlementRect(o, s, x + 18, ry, inner * 0.6f, 30), row.StatLabel(n),
                    SettlementPx(13, s), UiTheme.Muted, TextAnchor.MiddleLeft, false);
                UiTheme.Label(SettlementRect(o, s, x + 18 + inner * 0.4f, ry, inner * 0.6f, 30), row.StatValue(n),
                    SettlementPx(17, s), best ? UiTheme.BrassBright : UiTheme.Ink, TextAnchor.MiddleRight, true);
            }

            DrawSettlementCardItems(view, row, x + 12, y + 380, w - 24, 48, s, o);

            string healthPrefix = view.Text("HP ", "生命 ");
            if (text.healthPrefix != healthPrefix)
            {
                string foot = "";
                if (row.HasResources)
                {
                    if (row.HealthLine.Length > 0) foot += healthPrefix + row.HealthLine + "  ";
                    if (row.ArmorLine.Length > 0) foot += view.Text("Armor ", "护甲 ") + row.ArmorLine + "  ";
                    if (row.KeysLine.Length > 0) foot += view.Text("Keys ", "钥匙 ") + row.KeysLine + "  ";
                    if (row.CurrencyLine.Length > 0) foot += view.Text("Shells ", "金币 ") + row.CurrencyLine + "  ";
                    if (row.BlanksLine.Length > 0) foot += view.Text("Blanks ", "空白弹 ") + row.BlanksLine;
                }
                else foot = view.Text("Active ", "参战 ") + row.Participation;
                text.healthPrefix = healthPrefix;
                text.footer = foot.Trim();
            }
            UiTheme.Label(SettlementRect(o, s, x + 12, y + h - 30, w - 24, 22), text.footer, SettlementPx(12, s),
                UiTheme.Faint, TextAnchor.MiddleCenter, false);
        }

        private void DrawSettlementCardItems<T>(T view, IRow row, float x, float y, float w, float h,
            float s, Vector2 o) where T : IPage
        {
            Rect box = SettlementRect(o, s, x, y, w, h);
            UiTheme.Fill(box, UiTheme.WithAlpha(UiTheme.Backdrop, 0.55f));
            UiTheme.Frame(box, UiTheme.Line, Mathf.Max(1f, Mathf.Round(s)));
            if (row == null || row.ItemCount == 0)
            {
                UiTheme.Label(box, view.Text("No gear recorded", "无装备记录"), SettlementPx(11, s),
                    UiTheme.Faint, TextAnchor.MiddleCenter, false);
                return;
            }
            const float cellSize = 28f;
            const float gap = 4f;
            int maxIcons = Mathf.Max(1, Mathf.FloorToInt((w - 12f + gap) / (cellSize + gap)));
            bool overflow = row.ItemCount > maxIcons;
            int shown = overflow ? Mathf.Max(1, maxIcons - 1) : row.ItemCount;
            int slotsToDraw = shown + (overflow ? 1 : 0);
            float totalW = slotsToDraw * cellSize + Mathf.Max(0, slotsToDraw - 1) * gap;
            float startX = x + (w - totalW) * 0.5f;
            float iconY = y + (h - cellSize) * 0.5f;
            Color before = GUI.color;
            for (int i = 0; i < shown; i++)
            {
                int pickupId = row.Item(i);
                Rect cellRect = SettlementRect(o, s, startX + i * (cellSize + gap), iconY, cellSize, cellSize);
                UiTheme.Fill(cellRect, UiTheme.Surface);
                UiTheme.Frame(cellRect, UiTheme.WithAlpha(UiTheme.Border, 0.7f), Mathf.Max(1f, Mathf.Round(s)));
                view.ItemIcon(row.Slot, pickupId, cellRect, s, before);
            }
            if (overflow)
            {
                Rect moreRect = SettlementRect(o, s, startX + shown * (cellSize + gap), iconY, cellSize, cellSize);
                UiTheme.Chip(moreRect, "+" + (row.ItemCount - shown), SettlementPx(11, s),
                    UiTheme.BrassDeep, UiTheme.BrassBright);
            }
            GUI.color = before;
        }
    }
}
