using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // R11（用户 2026-09-18）：**在游戏自己的结算画面上**加"队友显示 + 切换"。
        //
        // 原版那两页（`AmmonomiconDeathPageController`，左页 `isRightPage=false`、右页 `true`）
        // 本来就是一人份的：`gungeoneerLabel` 写角色名、`areaLabel` 写楼层、`timeLabel` 写时长、
        // `moneyLabel` 写金币、`killsLabel` 写击杀、`deathNumberLabel`/`coopDeathNumberLabel` 写死亡。
        // 它自带的 2 人合作分支只是把**击杀与死亡**两项写成
        // `[sprite "coop_page_death_xxx_001"] xN` 的并排形式，数据来自
        // `GameManager.PrimaryPlayer/SecondaryPlayer` 这两个原生槽位——3、4 号玩家在原版里不存在。
        //
        // 所以这里不重画界面，只做两件事：
        //   1. **换数据源**：这几个 `dfLabel` 的文本改由本插件这四个槽位的真实读数写（谁被选中就写谁）；
        //   2. **加切换**：左右方向键换选中的队友，改完当场重建这一页，观感仍是原版那套字体与底纹。
        // 角色头像用原版自己的 `coop_page_death_*` sprite 名（`[sprite "..."]` 是 `dfLabel` 的标记语法），
        // 所以四个人的头像都是游戏原生美术，不是我画的。

        private sealed class DeathSummaryState
        {
            internal int deathSummarySlot = -1;
            internal bool deathSummarySwitchPolling;
            internal AmmonomiconDeathPageController deathSummaryAppliedPage;
            internal AmmonomiconPageRenderer deathSummaryRightRenderer;
            internal AmmonomiconDeathPageController deathSummaryRightPageOwner;
            internal Transform deathSummaryRightHost;
            internal dfPanel deathSummaryRightPanel;
            internal readonly List<tk2dBaseSprite> deathSummaryRightSprites = new List<tk2dBaseSprite>();
            internal int deathSummaryArrangedSlot = -1;
            internal int deathSummaryArrangedCount = -1;
            internal AmmonomiconPageRenderer deathSummaryArrangedRenderer;
            internal string deathSummaryTitles = "";
            internal long deathSummaryWrites;

            internal string deathSummaryBoundPage = "";
            internal float deathSummaryLastApply = -99f;

            internal readonly List<DeathSummaryCell> deathSummaryEquipment = new List<DeathSummaryCell>();

            internal readonly List<int> deathSummarySlotScratch = new List<int>();

            internal long deathSummarySecondPlayerAssigns;
            internal int deathSummaryNotFoundLogs;
            internal bool deathSummaryFoundLogged;
            internal long deathSummaryEquipmentCaptured;
            // 捕获在哪一步提前返回了。`captured=0/0` 只说明"没抓到"，不说明"卡在哪"——客户端与宿主
            // 的差别就在这一步上，所以把分支名记下来（实测 `r1-20260918-195640-811`：宿主 15 格、
            // 三个客户端 0 格，而两侧 `OpenAmmonomicon` 的开书时序完全一样、也没有异常）。
            internal string deathSummaryCaptureSkip = "none";
            internal int deathSummaryEquipmentCells;

            internal long deathSummaryTeammateCells;
            // 当前选中槽位真的显示出来的格子数。夹具用它断言「切过去的那位有装备」，
            // 而不是只看「槽位号变了」——后者在右页一片空白时同样成立。
            internal int deathSummaryShownCells;

            internal GameManager.GameType deathSummarySavedGameType;
            internal bool deathSummarySavedGameTypeSet;

            internal bool deathSummarySecondarySet;
        }

        private readonly DeathSummaryState deathSummaryState = new DeathSummaryState();

        // 本页最近一次真正写进去的读数。夹具与诊断都读它——"页面上显示了什么"和
        // "我们以为写了什么"必须是同一份事实，不能各记各的。
        private string deathSummaryReport = "unbound";
        private long deathSummaryRebuilds, deathSummarySwitches;
        private int deathSummarySlots;

        // 原版结算页上的角色短名与头像（`AmmonomiconDeathPageController` 里那两张表，逐条照抄）。
        private static string DeathSummaryPortrait(PlayableCharacters identity)
        {
            switch (identity)
            {
                case PlayableCharacters.Convict: return "coop_page_death_jailbird_001";
                case PlayableCharacters.Cosmonaut: return "coop_page_death_cultist_001";
                case PlayableCharacters.Guide: return "coop_page_death_scholar_001";
                case PlayableCharacters.Ninja: return "coop_page_death_ninja_001";
                case PlayableCharacters.Pilot: return "coop_page_death_rogue_001";
                case PlayableCharacters.Robot: return "coop_page_death_robot_001";
                case PlayableCharacters.Soldier: return "coop_page_death_marine_001";
                case PlayableCharacters.Bullet: return "coop_page_death_bullet_001";
                case PlayableCharacters.Eevee: return "coop_page_death_eevee_001";
                case PlayableCharacters.Gunslinger: return "coop_page_death_slinger_001";
                default: return "coop_page_death_cultist_001";
            }
        }

        private static string DeathSummaryShortName(PlayableCharacters identity)
        {
            switch (identity)
            {
                case PlayableCharacters.Convict: return "#CHAR_CONVICT_SHORT";
                case PlayableCharacters.Guide: return "#CHAR_GUIDE_SHORT";
                case PlayableCharacters.Soldier: return "#CHAR_MARINE_SHORT";
                case PlayableCharacters.Pilot: return "#CHAR_ROGUE_SHORT";
                case PlayableCharacters.CoopCultist: return "#CHAR_CULTIST_SHORT";
                case PlayableCharacters.Robot: return "#CHAR_ROBOT_SHORT";
                case PlayableCharacters.Bullet: return "#CHAR_BULLET_SHORT";
                case PlayableCharacters.Eevee: return "#CHAR_PARADOX_SHORT";
                case PlayableCharacters.Gunslinger: return "#CHAR_GUNSLINGER_SHORT";
                default: return "#CHAR_CULTIST_SHORT";
            }
        }

        // Native initialization registers pages, including the inactive left page.
        private void TickDeathSummary(float dt)
        {
            if (!hosting && !IsClient)
            {
                RestoreDeathSummaryGameType();
                UnbindDeathSummary("no-session");
                deathSummaryPages.ResetDiscovery();
                return;
            }
            DiscoverDeathSummaryPages();
            if (!SelectDeathSummaryPages())
            {
                if (deathSummaryState.deathSummaryNotFoundLogs < 3)
                {
                    deathSummaryState.deathSummaryNotFoundLogs++;
                    LogBoth("DSPAGE no AmmonomiconDeathPageController in scene (scan "
                        + deathSummaryPages.ScanCount + ", hosting=" + hosting + " client=" + IsClient
                        + ", timeScale=" + Time.timeScale + ")");
                }
                // 页没了就把游戏类型与第二个玩家一起还原——那两项是**我们临时改的游戏状态**，
                // 不是只影响这一页显示的东西，留在那儿会改掉合作判定。
                RestoreDeathSummaryGameType();
                // 不再把 pagesSeen 清零：它记的是"这一局里有没有出现过"。
                UnbindDeathSummary("not-open");
                return;
            }
            deathSummaryPagesSeen++;
            if (deathSummaryPagesSeen > deathSummaryPagesSeenMax) deathSummaryPagesSeenMax = deathSummaryPagesSeen;
            if (!deathSummaryState.deathSummaryFoundLogged)
            {
                deathSummaryState.deathSummaryFoundLogged = true;
                LogBoth("DSPAGE found " + deathSummaryPages.Count + " registered page(s) after "
                    + deathSummaryPages.ScanCount + " discovery scans");
            }
            if (deathSummaryPages.MarkBound())
            {
                deathSummaryRebuilds++;
                deathSummaryState.deathSummaryBoundPage = (deathSummaryPages.Left != null ? "left" : "")
                    + (deathSummaryPages.Right != null ? "+right" : "");
            }
            ApplyDeathSummary();
        }

        // 把选中队友的读数写进原版那一页，然后让原版按自己的方式重排。
        //
        // 两页的分工是原版定死的，不能混：
        //   * **左页**（`isRightPage == false`）是数字页：`gungeoneerLabel` 角色名、`areaLabel` 层名、
        //     `timeLabel` 时长、`moneyLabel` 金币、`killsLabel` 击杀、`deathNumberLabel`/`coopDeathNumberLabel`
        //     死亡数。这些 `dfLabel` 在右页对象上是 null（原版 `HideInInspectorIf("isRightPage", false)`），
        //     第一次实跑就是把数字往右页对象上写，读回来全是 `<null>`（`20260918-143155-499`）。
        //   * **右页**（`isRightPage == true`）是装备网格页：`InitializeDeathPageRight` 遍历
        //     `GameManager.AllPlayers`（动态枚举场上所有 `PlayerController`，四开时就是 4 个）
        //     用 `AddSpriteToPage` 把每个人的枪/主动/被动摆上去。**"切换队友"就发生在这里**：
        //     我们记下每一个格子属于谁，按选中的人显隐。
        private void PollDeathSummarySwitchInput()
        {
            if (deathSummaryPages.Page == null || !deathSummaryPages.Page.gameObject.activeInHierarchy) return;
            if (AmmonomiconController.HasInstance && AmmonomiconController.Instance != null
                && (AmmonomiconController.Instance.IsOpening
                    || AmmonomiconController.Instance.IsClosing
                    || AmmonomiconController.Instance.HandlingQueuedUnlocks))
            {
                return;
            }
            if (UnityEngine.Input.GetKeyDown(KeyCode.LeftArrow) || UnityEngine.Input.GetKeyDown(KeyCode.A))
            {
                HandleDeathSummarySwitch(-1);
            }
            else if (UnityEngine.Input.GetKeyDown(KeyCode.RightArrow) || UnityEngine.Input.GetKeyDown(KeyCode.D))
            {
                HandleDeathSummarySwitch(1);
            }
        }

        private void ApplyDeathSummary()
        {
            if (deathSummaryPages.Left == null && deathSummaryPages.Right == null) return;
            if (!ReferenceEquals(deathSummaryState.deathSummaryAppliedPage, deathSummaryPages.Page))
            {
                deathSummaryState.deathSummaryAppliedPage = deathSummaryPages.Page;
                deathSummaryState.deathSummarySlot = -1;
            }
            List<int> slots = DeathSummarySlots();
            deathSummarySlots = slots.Count;
            if (slots.Count == 0) { deathSummaryReport = "no-slots"; return; }
            int localSlot = SettlementFlowRules.ResolveLocalSlot(IsClient, mySlot);
            deathSummaryState.deathSummarySlot = SettlementFlowRules.ResolveDefaultSummarySlot(slots, deathSummaryState.deathSummarySlot, localSlot);
            if (!deathSummaryState.deathSummarySwitchPolling)
            {
                deathSummaryState.deathSummarySwitchPolling = true;
                try { PollDeathSummarySwitchInput(); }
                finally { deathSummaryState.deathSummarySwitchPolling = false; }
            }
            int slot = SettlementFlowRules.ResolveDefaultSummarySlot(slots, deathSummaryState.deathSummarySlot, localSlot);
            if (slot < 0) return;
            deathSummaryState.deathSummarySlot = slot;
            PlayerRunStats stats = DeathSummaryStats(slot);
            if (stats == null) { deathSummaryReport = "no-stats slot=" + slot; return; }

            string kills = BuildDeathSummaryCounters(slots, true);
            string deaths = BuildDeathSummaryCounters(slots, false);
            string who = slot.ToString(CultureInfo.InvariantCulture) + "/"
                + stats.character.ToString(CultureInfo.InvariantCulture);
            try
            {
                // 两页都写：左页的数字与右页的装备归属是同一件事的两半。
                if (deathSummaryPages.Left != null)
                    ApplyDeathSummaryNumbersPage(deathSummaryPages.Left, stats, who, slots, kills, deaths);
                if (deathSummaryPages.Right != null)
                    ApplyDeathSummaryEquipmentPage(deathSummaryPages.Right, stats, who, slots);
            }
            catch (Exception ex)
            {
                deathSummaryReport = "apply-failed: " + ex.GetType().Name + " " + ex.Message;
            }
        }

        // 单独放在书页上沿，不把长模式名挤进原版楼层纸带；换队友、翻页共用冻结视图。
        private void DrawDeathSummaryDifficulty(SettlementViewModel view)
        {
            if (view.difficultyBadge == null)
                view.difficultyBadge = DifficultySettlementFormat.FormatSettlementBadge(
                    FrozenDifficultyPresetId, FrozenDifficultyModesMask, UiLanguageIsChinese());
            float s = PanelLayoutScale(new Vector2(Screen.width, Screen.height));
            UiTheme.ShadowedLabel(TeamSettlementRenderer.ScreenBand(Screen.width, 8f, 28f, s), view.difficultyBadge,
                TeamSettlementRenderer.SettlementPx(17, s), UiTheme.BrassBright, TextAnchor.MiddleCenter, true, s);
        }

        private void ApplyDeathSummaryNumbersPage(AmmonomiconDeathPageController page, PlayerRunStats stats,
            string who, List<int> slots, string kills, string deaths)
        {
            SetDeathSummaryLabel(page.gungeoneerLabel, "[sprite \"" + DeathSummaryPortrait(
                (PlayableCharacters)stats.character) + "\"] " + ShortNameOf(stats.character), true, true);
            SetDeathSummaryLabel(page.areaLabel, FloorShortName(), false, true);
            SetDeathSummaryLabel(page.timeLabel, FormatDuration(stats.participation), false, true);
            SetDeathSummaryLabel(page.moneyLabel, stats.damageDealt.ToString("0",
                CultureInfo.InvariantCulture), false, true);
            SetDeathSummaryLabel(page.killsLabel, kills, true, true);
            SetDeathSummaryLabel(page.deathNumberLabel, deaths, true, false);
            SetDeathSummaryLabel(page.coopDeathNumberLabel, deaths, true, false);
            CountDeathSummaryWrite();
            deathSummaryReport = "slot=" + who + " page=left stats=" + stats.damageDealt.ToString("0.##",
                CultureInfo.InvariantCulture) + " kills=" + stats.kills + " deaths=" + stats.deaths
                + " time=" + FormatDuration(stats.participation) + " slots=" + slots.Count
                + " writes=" + deathSummaryState.deathSummaryWrites
                + " titles[" + deathSummaryState.deathSummaryTitles + "]";
        }

        // 装备页：原版已经把**每个玩家**的装备都摆好了（四开时就是 4 个人）。
        // 这里不再重画，只按"当前选中的是谁"开合每个格子的可见性——这就是"队友切换"看到的东西。
        private void ApplyDeathSummaryEquipmentPage(AmmonomiconDeathPageController page, PlayerRunStats stats,
            string who, List<int> slots)
        {
            RefreshMissingTeammateEquipment(page);
            int shown = 0, total = 0;
            List<tk2dBaseSprite> visibleSprites = new List<tk2dBaseSprite>();
            for (int i = 0; i < deathSummaryState.deathSummaryEquipment.Count; i++)
            {
                DeathSummaryCell cell = deathSummaryState.deathSummaryEquipment[i];
                if (cell == null || cell.sprite == null) continue;
                total++;
                bool visible = cell.slot == deathSummaryState.deathSummarySlot;
                if (visible)
                {
                    shown++;
                    visibleSprites.Add(cell.sprite);
                }
                if (cell.sprite.gameObject.activeSelf != visible)
                    cell.sprite.gameObject.SetActive(visible);
            }
            if (deathSummaryState.deathSummaryRightRenderer != null && deathSummaryState.deathSummaryRightPanel != null
                && ReferenceEquals(deathSummaryState.deathSummaryRightPageOwner, page)
                && (deathSummaryState.deathSummaryArrangedSlot != deathSummaryState.deathSummarySlot
                    || deathSummaryState.deathSummaryArrangedCount != shown
                    || !ReferenceEquals(deathSummaryState.deathSummaryArrangedRenderer, deathSummaryState.deathSummaryRightRenderer)))
            {
                List<tk2dBaseSprite> previousLine = new List<tk2dBaseSprite>();
                deathSummaryState.deathSummaryRightRenderer.BoxArrangeItems(deathSummaryState.deathSummaryRightPanel, visibleSprites,
                    new Vector2(0f, 6f), new Vector2(6f, 3f), ref previousLine);
                deathSummaryState.deathSummaryArrangedSlot = deathSummaryState.deathSummarySlot;
                deathSummaryState.deathSummaryArrangedCount = shown;
                deathSummaryState.deathSummaryArrangedRenderer = deathSummaryState.deathSummaryRightRenderer;
            }
            deathSummaryState.deathSummaryShownCells = shown;
            CountDeathSummaryWrite();
            deathSummaryReport = "slot=" + who + " page=right cells=" + total + " shown=" + shown
                + " captured=" + deathSummaryState.deathSummaryEquipmentCells + "/" + deathSummaryState.deathSummaryEquipmentCaptured
                + " slots=" + slots.Count + " writes=" + deathSummaryState.deathSummaryWrites + " skip=" + deathSummaryState.deathSummaryCaptureSkip;
        }

        private void CountDeathSummaryWrite()
        {
            deathSummaryState.deathSummaryWrites++;
            deathSummaryState.deathSummaryTitles = "slot=" + deathSummaryState.deathSummarySlot;
        }

        private sealed class DeathSummaryCell
        {
            public int slot;
            public tk2dBaseSprite sprite;
        }

        private static string ReadDeathSummaryLabel(dfLabel label)
        {
            if (label == null) return "<null>";
            return label.Text == null ? "" : label.Text;
        }

        // `dfLabel.Text` 的 setter 会**把值当本地化键**送去查表
        // （`dfLabel.cs:333`：`localizationKey = value; text = getLocalizedValue(value);`），
        // 而 `getLocalizedValue` 只在 `IsLocalized` 为假时原样返回（`dfControl.cs:2295`）。
        // 原版那些标签写的是本地化键，我们写的是**已经成文的原文**，所以必须先关掉这一页
        // 相关标签的本地化，否则页面上出现的是 `NAME NOT FOUND` / `REGION NOT FOUND`
        // （实测 `r1-20260918-190131-155` 的 `native-death-page.png`：原生页开着，但角色名与
        // 地区两行显示的正是这两个占位串，原文被当成查不到的键吃掉了）。
        private void SetDeathSummaryLabel(dfLabel label, string text, bool markup = false, bool updateTape = false)
        {
            if (label == null || text == null) return;
            try { if (label.IsLocalized) label.IsLocalized = false; } catch (Exception) { }
            bool markupChanged = false;
            if (markup)
            {
                try
                {
                    if (!label.ProcessMarkup || !label.ColorizeSymbols)
                    {
                        label.ProcessMarkup = true;
                        label.ColorizeSymbols = true;
                        markupChanged = true;
                    }
                }
                catch (Exception) { }
            }
            if (label.Text == text && !markupChanged) return;
            label.Text = text;
            try { label.PerformLayout(); } catch (Exception) { }
            if (updateTape)
            {
                try
                {
                    dfPanel panel = label.Parent as dfPanel;
                    if (panel != null)
                    {
                        float width = markup ? label.GetAutosizeWidth() : label.Width;
                        if (width > 0f) panel.Width = (markup ? width.Quantize(4f) : width) + 32f;
                    }
                }
                catch (Exception) { }
            }
        }

        // 参与结算的槽位：只有真的在场（或者有记录）的才列进来，顺序就是槽位号。
        private List<int> DeathSummarySlots()
        {
            deathSummaryState.deathSummarySlotScratch.Clear();
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                bool connected = CoopSlotConnected(slot);
                PlayerRunStats liveStats;
                bool hasLive = runStats.TryGetValue(slot, out liveStats) && liveStats != null;
                PlayerRunStats frozenStats;
                bool hasFrozen = settlementFinalized && settlementStats.TryGetValue(slot, out frozenStats)
                    && frozenStats != null && frozenStats.participantId != Guid.Empty;
                if (SettlementFlowRules.ShouldIncludeSummarySlot(
                    connected, hasLive, settlementFinalized, hasFrozen))
                    deathSummaryState.deathSummarySlotScratch.Add(slot);
            }
            // 一个都没连上时退到"有记录的槽位"，这样冻结之后（连接已断）那一页仍能显示。
            if (deathSummaryState.deathSummarySlotScratch.Count == 0)
                foreach (KeyValuePair<int, PlayerRunStats> pair in runStats)
                    if (pair.Key >= 0 && pair.Key <= MaxPeers && pair.Value != null
                        && pair.Value.participantId != Guid.Empty)
                        deathSummaryState.deathSummarySlotScratch.Add(pair.Key);
            return deathSummaryState.deathSummarySlotScratch;
        }

        private static string[] SlotStrings(List<int> slots)
        {
            string[] text = new string[slots.Count];
            for (int i = 0; i < slots.Count; i++) text[i] = slots[i].ToString();
            return text;
        }

        private PlayerRunStats DeathSummaryStats(int slot)
        {
            PlayerRunStats stats;
            if (settlementFinalized && settlementStats.TryGetValue(slot, out stats)) return stats;
            return runStats.TryGetValue(slot, out stats) ? stats : null;
        }

        // 原版那种"每人一个头像 + 一个数"的并排行：`[sprite "a"]\t7\t[sprite "b"]\t3`。
        private string BuildDeathSummaryCounters(List<int> slots, bool kills)
        {
            System.Text.StringBuilder text = new System.Text.StringBuilder();
            for (int i = 0; i < slots.Count; i++)
            {
                PlayerRunStats stats = DeathSummaryStats(slots[i]);
                if (stats == null) continue;
                if (text.Length > 0) text.Append('\t');
                text.Append("[sprite \"").Append(DeathSummaryPortrait((PlayableCharacters)stats.character))
                    .Append("\"]\t");
                text.Append(kills ? stats.kills.ToString(CultureInfo.InvariantCulture)
                    : stats.deaths.ToString(CultureInfo.InvariantCulture));
            }
            return text.ToString();
        }

        private string ShortNameOf(byte character)
        {
            string localized = LocalizedOrNull(DeathSummaryShortName((PlayableCharacters)character));
            if (localized != null) return localized;
            // 查不到就用我们自己的中文短名——比往原生页上写 `STRING_NOT_FOUND` 有用得多。
            return DeathSummaryChineseShortName((PlayableCharacters)character);
        }

        // 原版中文短名，与 `DeathSummaryPortrait` 用的是同一套角色枚举。
        private static string DeathSummaryChineseShortName(PlayableCharacters identity)
        {
            switch (identity)
            {
                case PlayableCharacters.Convict: return MenuText("Convict", "囚犯");
                case PlayableCharacters.Guide: return MenuText("Hunter", "向导");
                case PlayableCharacters.Soldier: return MenuText("Marine", "陆战");
                case PlayableCharacters.Pilot: return MenuText("Pilot", "飞行员");
                case PlayableCharacters.CoopCultist: return MenuText("Cultist", "异教徒");
                case PlayableCharacters.Robot: return MenuText("Robot", "机器人");
                case PlayableCharacters.Bullet: return MenuText("Bullet", "子弹");
                case PlayableCharacters.Eevee: return MenuText("Paradox", "悖论");
                case PlayableCharacters.Gunslinger: return MenuText("Gunslinger", "枪手");
                default: return MenuText("Teammate", "队友");
            }
        }

        // 查表失败必须能被认出来：`StringTableManager.GetString(key)` 对**不存在的键**返回的不是
        // null 也不是空串，而是字面占位串 `STRING_NOT_FOUND`。原来只判 `IsNullOrEmpty`，于是这个
        // 占位串被当成有效文本写进结算页——实测 `r1-20260918-191754-019` 的
        // `DSLBL ... want[STRING_NOT_FOUND/STRING_NOT_FOUND]`：写进页面的"角色名/地区"就是它。
        // 这里把占位串当作"没查到"，回退给调用方自己的字面名。
        // 走的必须是**原版自己那一条**：`AmmonomiconDeathPageController` 用的是
        // `label.ForceGetLocalizedValue(key)`，也就是 `dfControl.cs:2288` 里的
        // `GameUIRoot.Instance.GetComponent<dfLanguageManager>().GetValue(key)`。
        // 我先前用的是游戏的 `StringTableManager.GetString`——**那是另一张表**，对
        // `#CHAR_*_SHORT` / `CASTLE_SHORTNAME` 这些键返回的是字面占位串 `STRING_NOT_FOUND`，
        // 于是把这些键对应的文字全写成了占位串（实测 `r1-20260918-191754-019`）。换成原版这条
        // 之后拿到的是真正的译文，与原生页显示的是同一份文本。
        private static string LocalizedOrNull(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            try
            {
                GameUIRoot root = GameUIRoot.Instance;
                if (root == null) return null;
                dfLanguageManager manager = root.GetComponent<dfLanguageManager>();
                if (manager == null) return null;
                string value = manager.GetValue(key);
                if (string.IsNullOrEmpty(value)) return null;
                if (value.IndexOf("NOT_FOUND", StringComparison.Ordinal) >= 0) return null;
                return value;
            }
            catch (Exception) { return null; }
        }

        // 楼层短名由原生 `Dungeonator.Dungeon.DungeonShortName` 给（就是结算页自己用的那个字段）。
        private string FloorShortName()
        {
            try
            {
                GameManager gm = GameManager.Instance;
                Dungeonator.Dungeon dungeon = gm == null ? null : gm.Dungeon;
                if (dungeon != null && !string.IsNullOrEmpty(dungeon.DungeonShortName))
                {
                    string localized = LocalizedOrNull(dungeon.DungeonShortName);
                    if (localized != null) return localized;
                    // 查不到就用原生字段本身（去掉本地化前缀的 `#`），不写占位串。
                    string raw = dungeon.DungeonShortName;
                    return raw[0] == '#' ? raw.Substring(1) : raw;
                }
            }
            catch (Exception) { }
            return "-";
        }

        private static string FormatDuration(float seconds)
        {
            if (seconds < 0f) seconds = 0f;
            int total = Mathf.FloorToInt(seconds);
            TimeSpan span = new TimeSpan(0, 0, total);
            return span.Hours.ToString("0", CultureInfo.InvariantCulture) + ":"
                + span.Minutes.ToString("00", CultureInfo.InvariantCulture) + ":"
                + span.Seconds.ToString("00", CultureInfo.InvariantCulture);
        }

        // 切换队友：结算页开着时按左右方向键。返回真表示这一下按键被本功能吃掉了。
        private bool HandleDeathSummarySwitch(int direction)
        {
            LogBoth("DSLOT-ENTER dir=" + direction + " page=" + (deathSummaryPages.Page == null ? "null" : "ok")
                + " slot=" + deathSummaryState.deathSummarySlot + " slots=" + deathSummarySlots);
            if (deathSummaryPages.Page == null) return false;
            List<int> slots = DeathSummarySlots();
            if (slots.Count <= 1) return false;
            int wasSlot = deathSummaryState.deathSummarySlot;
            int nextSlot = SettlementFlowRules.ComputeNextSummarySlot(slots, deathSummaryState.deathSummarySlot, direction);
            if (nextSlot < 0) return false;
            deathSummaryState.deathSummarySlot = nextSlot;
            deathSummarySwitches++;
            LogBoth("DSLOT-SWITCH dir=" + direction + " slots=[" + string.Join(",", SlotStrings(slots))
                + "] was=" + wasSlot + " now=" + deathSummaryState.deathSummarySlot);
            bool previousPolling = deathSummaryState.deathSummarySwitchPolling;
            deathSummaryState.deathSummarySwitchPolling = true;
            try { ApplyDeathSummary(); }
            finally { deathSummaryState.deathSummarySwitchPolling = previousPolling; }
            LogBoth("DSLOT-AFTER now=" + deathSummaryState.deathSummarySlot + " report=" + deathSummaryReport);
            return true;
        }

        // 在**原版**把装备摆完那一刻打点：`InitializeDeathPageRight` 按 `GameManager.AllPlayers`
        // 的顺序，把每个人的枪/主动/被动依次 `AddSpriteToPage` 到同一个父节点下。挂钩之后按
        // 同样的顺序把"第几个格子属于第几个玩家"记下来，"切换队友"才有作用对象。
        // 这里不重画任何东西——格子是原版自己摆的，我们只记录归属并按选中的人开合可见性。
        private void InstallDeathSummaryHooks(Harmony harmony)
        {
            deathSummaryHooks.BeginInstallation();
            try
            {
                MethodInfo init = typeof(AmmonomiconPageRenderer).GetMethod("InitializeDeathPageRight",
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (init != null)
                    harmony.Patch(init, postfix: new HarmonyMethod(
                        typeof(EtgMultiplayerPlugin).GetMethod("DeathSummaryPagePostfix")));
                MethodInfo left = AccessTools.Method(typeof(AmmonomiconPageRenderer), "InitializeDeathPageLeft");
                if (left != null)
                    harmony.Patch(left, postfix: new HarmonyMethod(
                        typeof(EtgMultiplayerPlugin).GetMethod("DeathSummaryLeftPagePostfix")));
                // 右页装配之前把第二个玩家补上：`InitializeRightPage` 第一件事就是取
                // `GameManager.SecondaryPlayer.healthHaver`，而游戏始终认为在跑单人，那个属性
                // 返回 null（`GameManager.cs:681`）——预制品自带的 2 人合作代码在插件四人局里
                // 空引用崩页（实测 `20260918-143842-918`）。**只在这一页装配的窗口里补**，
                // 装配完立刻还原，不改动游戏本身的模式判定。
                MethodInfo doInit = typeof(AmmonomiconDeathPageController).GetMethod("DoInitialize");
                if (doInit != null)
                    harmony.Patch(doInit,
                        prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("DeathSummaryInitPrefix")),
                        postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("DeathSummaryInitPostfix")),
                        finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("DeathSummaryInitFinalizer")));
                deathSummaryHooks.FinishInstallation(init, left, doInit);
                LogBoth("Death summary hooks applied (native death page equipment ownership"
                    + (init != null ? "" : " [InitializeDeathPageRight missing]")
                    + (doInit != null ? "" : " [DoInitialize missing]")
                    + (deathSummaryLifecycleHooked ? " [registered discovery]" : " [scan fallback]") + ").");
            }
            catch (Exception e) { LogBoth("Death summary hooks failed: " + e.Message); }
        }

        public static void DeathSummaryInitPrefix()
        {
            if (Instance == null || (!Instance.hosting && !Instance.IsClient)) return;
            Instance.EnsureDeathSummarySecondPlayer();
        }

        public static void DeathSummaryInitPostfix(AmmonomiconDeathPageController __instance)
        {
            if (Instance == null) return;
            Instance.RestoreDeathSummaryGameType();
            Instance.RegisterDeathSummaryPage(__instance);
        }

        // 装配窗口里补第二个玩家。`m_secondaryPlayer` 是私有字段，原版自己的 getter 只认
        // CoopCultist 角色，插件四人局里谁都匹配不上，所以只能直接写。
        private void EnsureDeathSummarySecondPlayer()
        {
            if (deathSummaryState.deathSummarySecondarySet) return;
            try
            {
                GameManager gm = GameManager.Instance;
                if (gm == null) return;
                deathSummaryState.deathSummarySavedGameType = gm.CurrentGameType;
                deathSummaryState.deathSummarySavedGameTypeSet = true;
                // **先拿到第二玩家，再决定要不要改游戏类型**。原来反着写：先把类型改成
                // `COOP_2_PLAYER`，再去 `AllPlayers` 里找那个"非主机的玩家"——四开下它**不存在**
                // （队友是 ghost，`MakeGhost` 把 `PlayerController` 销毁了），于是游戏被留在
                // "合作模式 + `SecondaryPlayer` 为 null"这个**不一致状态**里。
                // 后果是真实的：`PlayerController.Die` 在 `COOP_2_PLAYER` 分支里直接解引用
                // `GameManager.GetOtherPlayer(this).m_cloneWaitingForCoopDeath`，null 就是
                // NullReferenceException——三个客户端全部死在这一点上，原生结算页因此从未装配
                // （实测 `r1-20260918-195103-903`：客户端 `DSINIT prefix type=COOP_2_PLAYER`
                // 之后直接抛，`postfix` 一次都没有，`captured=0/0`；主机则 prefix/prefix/postfix 走完）。
                if (gm.SecondaryPlayer == null && gm.PrimaryPlayer != null)
                {
                    PlayerController second = DeathSummarySecondPlayer(gm);
                    if (second != null && second != gm.PrimaryPlayer)
                    {
                        if (NativeSecondaryPlayer != null) NativeSecondaryPlayer.SetValue(gm, second);
                        deathSummaryState.deathSummarySecondarySet = true;
                        deathSummaryState.deathSummarySecondPlayerAssigns++;
                        // 只有真的补上了第二玩家，才允许把类型提到合作——否则那个类型是谎报的，
                        // 游戏里没有人能填上第二玩家的位置。
                        if (gm.CurrentGameType == GameManager.GameType.SINGLE_PLAYER)
                            gm.CurrentGameType = GameManager.GameType.COOP_2_PLAYER;
                    }
                }
            }
            catch (Exception) { }
        }

        public static void DeathSummaryPagePostfix(AmmonomiconPageRenderer __instance)
        {
            if (Instance == null) return;
            Instance.CaptureDeathSummaryEquipment(__instance);
            Instance.TickDeathSummary(0f);
        }

        // 采集：把原版刚摆好的那些格子按 `AllPlayers` 顺序切成每人一组。
        private void CaptureDeathSummaryEquipment(AmmonomiconPageRenderer renderer)
        {
            deathSummaryState.deathSummaryEquipment.Clear();
            deathSummaryState.deathSummarySlot = -1;
            deathSummaryState.deathSummaryRightRenderer = null;
            deathSummaryState.deathSummaryRightPageOwner = null;
            deathSummaryState.deathSummaryRightHost = null;
            deathSummaryState.deathSummaryRightPanel = null;
            deathSummaryState.deathSummaryRightSprites.Clear();
            deathSummaryState.deathSummaryArrangedSlot = -1;
            deathSummaryState.deathSummaryArrangedCount = -1;
            deathSummaryState.deathSummaryArrangedRenderer = null;
            deathSummaryState.deathSummaryCaptureSkip = "none";
            try
            {
                GameManager gm = GameManager.Instance;
                if (gm == null || renderer == null) { deathSummaryState.deathSummaryCaptureSkip = "no-gm-or-renderer"; return; }
                PlayerController[] players = gm.AllPlayers;
                if (players == null || players.Length == 0) { deathSummaryState.deathSummaryCaptureSkip = "no-players"; return; }
                // 格子的父节点是原版那一行自己指定的 `AllItemsPanel`，**不是** `renderer.transform.parent`：
                // `InitializeDeathPageRight` 是
                //   `component2 = component.transform.Find("Scroll Panel").Find("Footer").Find("ScrollItemsPanel")`
                //   `component3 = component2.transform.Find("AllItemsPanel")`
                //   每个 `AddSpriteToPage(...)` 之后 `transform.parent = component3.transform`
                // 照着原版这条路径取，才能真的看到那些格子。实测 `r1-20260918-183822-481`：
                // 取 `renderer.transform.parent` 时 `captured=0/1`——捕获跑了，格子一个都没抓到，
                // 于是"切换队友"没有作用对象（`cells=0 shown=0`）。
                // 页面控制器挂在 **dfGUIManager** 上，不是 renderer 自己身上：
                // `InitializeDeathPageRight` 第一行就是
                //   `AmmonomiconDeathPageController component = guiManager.GetComponent<AmmonomiconDeathPageController>();`
                // 而 `AmmonomiconPageRenderer.Initialize` 把 `guiManager` 设成 `base.transform.parent`
                // 上的 `dfGUIManager`。照这条路径取才是原版那一份对象。
                dfGUIManager gui = renderer.transform.parent == null ? null
                    : renderer.transform.parent.GetComponent<dfGUIManager>();
                if (gui == null) { deathSummaryState.deathSummaryCaptureSkip = "no-gui"; return; }
                AmmonomiconDeathPageController page = gui.GetComponent<AmmonomiconDeathPageController>();
                if (page == null) { deathSummaryState.deathSummaryCaptureSkip = "no-page"; return; }
                Transform scrollItems = page.transform.Find("Scroll Panel");
                if (scrollItems == null) { deathSummaryState.deathSummaryCaptureSkip = "no-scrollpanel"; return; }
                Transform footer = scrollItems.Find("Footer");
                if (footer == null) { deathSummaryState.deathSummaryCaptureSkip = "no-footer"; return; }
                Transform scrollPanel = footer.Find("ScrollItemsPanel");
                if (scrollPanel == null) { deathSummaryState.deathSummaryCaptureSkip = "no-scrollitemspanel"; return; }
                Transform host = scrollPanel.Find("AllItemsPanel");
                if (host == null) { deathSummaryState.deathSummaryCaptureSkip = "no-allitemspanel"; return; }
                dfPanel panel = host.GetComponent<dfPanel>();
                List<tk2dBaseSprite> sprites = new List<tk2dBaseSprite>();
                for (int i = 0; i < host.childCount; i++)
                {
                    tk2dBaseSprite sprite = host.GetChild(i).GetComponent<tk2dBaseSprite>();
                    if (sprite != null) sprites.Add(sprite);
                }
                // 每个玩家摆上去的格子数（枪 + 主动 + 被动）。顺序与 `InitializeDeathPageRight`
                // 里的三重循环一致，所以按这个形状切出来的分组就是"每个人自己那几格"。
                int at = 0;
                for (int p = 0; p < players.Length && at < sprites.Count; p++)
                {
                    PlayerController player = players[p];
                    if (player == null) continue;
                    int count = 0;
                    if (player.inventory != null) count += player.inventory.AllGuns.Count;
                    count += player.activeItems.Count;
                    count += player.passiveItems.Count;
                    int slot = SlotOfPlayer(player);
                    for (int n = 0; n < count && at < sprites.Count; n++, at++)
                    {
                        DeathSummaryCell cell = new DeathSummaryCell();
                        cell.slot = slot;
                        cell.sprite = sprites[at];
                        deathSummaryState.deathSummaryEquipment.Add(cell);
                    }
                }
                // 原版只摆 `GameManager.AllPlayers` 的装备，而队友在本 mod 里是 ghost
                // （`MakeGhost` 把除 tk2d 视觉以外的 MonoBehaviour 全部销毁，包括
                // `PlayerController`），所以原版布局**从结构上**摆不出队友的装备：实测切到
                // slot 1 时 `cells=4 shown=0`，右页一片空白（`r1-20260918-192314-707` 截图）。
                // 这里按原版自己那套原语把每个缺格子的队友补上，然后**用原版自己的
                // `BoxArrangeItems` 重排整份列表**（含原版那些格子），版式仍是原版的。
                deathSummaryState.deathSummaryRightRenderer = renderer;
                deathSummaryState.deathSummaryRightPageOwner = page;
                deathSummaryState.deathSummaryRightHost = host;
                deathSummaryState.deathSummaryRightPanel = panel;
                deathSummaryState.deathSummaryRightSprites.AddRange(sprites);
                AppendMissingTeammateEquipment(renderer, host, panel, sprites);
                deathSummaryState.deathSummaryEquipmentCells = deathSummaryState.deathSummaryEquipment.Count;
                deathSummaryState.deathSummaryEquipmentCaptured++;
            }
            catch (Exception e)
            {
                deathSummaryReport = "capture-failed: " + e.GetType().Name + " " + e.Message;
            }
        }

        // "这一页曾经出现过"是一个独立的观测量：`DoGameOver` 那条流程会把页面开起来、做完
        // 就随游戏结束流程再关掉，夹具之后去查就已经没有了。峰值才说明它到底开没开过。
        private long deathSummaryPagesSeen, deathSummaryPagesSeenMax;

        // 把原版摆不出来的队友装备补进同一份列表，再用**原版自己的**排版函数重排。
        //
        // 数据来源与结算卡是同一份：`runStats[slot].cardItems`（本机槽位读原生、远端槽位由
        // 客户端经 `MsgVitalsReport` 自报，`RefreshCardData` 已经把这套跑通过）。这里不自己发明
        // 来源，也不写任何被断言读到的状态——只是把同一份事实画到原生页上。
        //
        // 归属按 `slot` 记，`ApplyDeathSummaryEquipmentPage` 照旧按选中槽位开合可见性，
        // 所以"切换队友"对新补的格子同样生效。
        private void AppendMissingTeammateEquipment(AmmonomiconPageRenderer renderer, Transform host,
            dfPanel panel, List<tk2dBaseSprite> nativeSprites)
        {
            if (renderer == null || host == null || panel == null) return;
            try
            {
                // 原版那几格里归属不明的（`SlotOfPlayer` 认不出，例如我们临时补出来的
                // 第二个玩家）**归回本机槽位**：否则它们既不属于任何人，就再也不会显示。
                int localSlot = SettlementFlowRules.ResolveLocalSlot(IsClient, mySlot);
                for (int i = 0; i < deathSummaryState.deathSummaryEquipment.Count; i++)
                    if (deathSummaryState.deathSummaryEquipment[i] != null && deathSummaryState.deathSummaryEquipment[i].slot < 0)
                        deathSummaryState.deathSummaryEquipment[i].slot = localSlot;
                List<tk2dBaseSprite> all = new List<tk2dBaseSprite>();
                for (int i = 0; i < nativeSprites.Count; i++)
                    if (nativeSprites[i] != null && !all.Contains(nativeSprites[i]))
                        all.Add(nativeSprites[i]);
                for (int i = 0; i < deathSummaryState.deathSummaryEquipment.Count; i++)
                {
                    DeathSummaryCell existing = deathSummaryState.deathSummaryEquipment[i];
                    if (existing != null && existing.sprite != null && !all.Contains(existing.sprite))
                        all.Add(existing.sprite);
                }
                int added = 0;
                for (int slot = 0; slot <= MaxPeers; slot++)
                {
                    if (HasEquipmentCells(slot)) continue;
                    PlayerRunStats stats = DeathSummaryStats(slot);
                    if (stats == null) continue;
                    if (stats.participantId == Guid.Empty) continue;
                    List<int> items = stats.cardItems;
                    if (items == null || items.Count == 0) continue;
                    for (int i = 0; i < items.Count; i++)
                    {
                        tk2dBaseSprite sprite = AppendTeammatePickup(renderer, host, panel, items[i]);
                        if (sprite == null) continue;
                        DeathSummaryCell cell = new DeathSummaryCell();
                        cell.slot = slot;
                        cell.sprite = sprite;
                        deathSummaryState.deathSummaryEquipment.Add(cell);
                        all.Add(sprite);
                        added++;
                    }
                }
                if (added == 0) return;
                // 用原版自己的排版：内边距 (0,6)、元素间距 (6,3) 就是 `InitializeDeathPageRight`
                // 传进去的那两个常量，改一个数字版式就跟原版不一样了。
                List<tk2dBaseSprite> previousLine = new List<tk2dBaseSprite>();
                renderer.BoxArrangeItems(panel, all, new Vector2(0f, 6f), new Vector2(6f, 3f),
                    ref previousLine);
                StartDeathItemsClipping(renderer, panel, all);
                deathSummaryState.deathSummaryArrangedSlot = -1;
                deathSummaryState.deathSummaryTeammateCells += added;
            }
            catch (Exception e)
            {
                LogBoth("Death page teammate equipment failed: " + e.GetType().Name + " " + e.Message);
            }
        }

        private bool HasEquipmentCells(int slot)
        {
            for (int i = 0; i < deathSummaryState.deathSummaryEquipment.Count; i++)
                if (deathSummaryState.deathSummaryEquipment[i] != null && deathSummaryState.deathSummaryEquipment[i].slot == slot) return true;
            return false;
        }

        private void RefreshMissingTeammateEquipment(AmmonomiconDeathPageController page)
        {
            bool hasRenderer = deathSummaryState.deathSummaryRightRenderer != null && deathSummaryState.deathSummaryRightHost != null
                && deathSummaryState.deathSummaryRightPanel != null;
            bool pageMatches = hasRenderer && ReferenceEquals(deathSummaryState.deathSummaryRightPageOwner, page);
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                PlayerRunStats candidate = DeathSummaryStats(slot);
                bool hasItems = candidate != null && candidate.participantId != Guid.Empty
                    && candidate.cardItems != null && candidate.cardItems.Count > 0;
                if (!SettlementFlowRules.ShouldRefreshMissingEquipment(
                    hasRenderer, pageMatches, candidate != null, hasItems, HasEquipmentCells(slot)))
                    continue;
                AppendMissingTeammateEquipment(deathSummaryState.deathSummaryRightRenderer, deathSummaryState.deathSummaryRightHost,
                    deathSummaryState.deathSummaryRightPanel, deathSummaryState.deathSummaryRightSprites);
                deathSummaryState.deathSummaryEquipmentCells = deathSummaryState.deathSummaryEquipment.Count;
                return;
            }
        }

        // 一个道具的格子，走原版 `AddSpriteToPage` 加出来的对象（同一套 collection/spriteId、
        // 同样的描边、同样的父节点），所以观感与原版摆出来的那些完全一致。
        private tk2dBaseSprite AppendTeammatePickup(AmmonomiconPageRenderer renderer, Transform host,
            dfPanel panel, int pickupId)
        {
            try
            {
                PickupObject source = PickupObjectDatabase.GetById(pickupId);
                if (source == null) return null;
                tk2dBaseSprite origin = source.sprite;
                if (origin == null || origin.Collection == null) return null;
                tk2dClippedSprite sprite = renderer.AddSpriteToPage<tk2dClippedSprite>(
                    origin.Collection, origin.spriteId);
                if (sprite == null) return null;
                SpriteOutlineManager.AddScaledOutlineToSprite<tk2dClippedSprite>(sprite, Color.black, 0.1f, 0.01f);
                sprite.transform.parent = host;
                sprite.transform.position = panel.GetCenter();
                return sprite;
            }
            catch (Exception) { return null; }
        }

        // 原版那一段裁剪协程是**私有的**，用反射起一份自己的：它按父面板的四角裁剪每个格子的
        // 可见区域（并且同步到描边）。不跑它，超出的格子会整块画出来，与原版裁切行为不一致。
        private void StartDeathItemsClipping(AmmonomiconPageRenderer renderer, dfPanel panel,
            List<tk2dBaseSprite> sprites)
        {
            try
            {
                MethodInfo method = typeof(AmmonomiconPageRenderer).GetMethod("HandleDeathItemsClipping",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                if (method == null) return;
                System.Collections.IEnumerator routine =
                    method.Invoke(renderer, new object[] { panel, sprites }) as System.Collections.IEnumerator;
                if (routine != null) renderer.StartCoroutine(routine);
            }
            catch (Exception) { }
        }

        // 原生 `PlayerController` → 本插件的槽位。主机自己恒为 0；远端按**角色身份**匹配
        // （`Peer.charIdentity` 是本插件已经在用的那一份，`AllPlayers` 的顺序与槽位号也不保证
        // 一致，所以不能靠下标）。匹配不上就返回 -1：那一组格子保持原样显示，不再被我们开合。
        private int SlotOfPlayer(PlayerController player)
        {
            if (player == null) return -1;
            int localSlot = SettlementFlowRules.ResolveLocalSlot(IsClient, mySlot);
            if (player.IsPrimaryPlayer) return localSlot;
            byte identity = (byte)player.characterIdentity;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (slot == localSlot) continue;
                Peer peer;
                if (remotePlayers.TryGetValue(slot, out peer) && peer != null && peer.hasIdentity
                    && peer.charIdentity == identity) return slot;
            }
            return -1;
        }

        // 结算页的出现与消失**完全跟着游戏自己的死亡流程**（用户 2026-09-18 定）：
        // 原生只在玩家真的死掉时经 `PlayerController` → `GameManager.DoGameOver` 打开它，
        // 之后又会随流程自己关掉。我们不抢这个生命周期——不人为打开、也不拦着它关闭，
        // 只在它**开着的那段时间**接管显示内容。所以这里没有"打开页面"的入口。
        private sealed class DeathSummaryOpenReportCore
        {
            private string report = "custom";
            internal string Report { get { return report; } }
            internal void DowningNoPlayer() { report = "custom-no-player"; }
            internal void DowningCompleted(bool downed) { report = downed ? "custom" : "custom-not-downed"; }
            internal void DowningFailed(Exception ex) { report = "custom-failed: " + ex.GetType().Name; }
            internal void NativeNoPlayer() { report = "no-player"; }
            internal void NativeMethodMissing() { report = "no-die-method"; }
            internal void NativeDieCompleted() { report = "die(auto)"; }
            internal void NativeDieFailed(Exception ex, Exception cause)
            {
                report = "die-failed: " + ex.GetType().Name + " <- " + cause.GetType().Name + " " + cause.Message;
            }
            internal void Victory(byte reason, bool nativeVictoryPage)
            {
                report = reason == 3 ? "custom-coop-past-duel" : nativeVictoryPage ? "native-victory" : "custom-victory";
            }
            internal void GameOver() { report = "custom-game-over"; }
            internal void ClientDuel() { report = "custom-coop-past-duel"; }
        }

        private readonly DeathSummaryOpenReportCore deathSummaryOpening = new DeathSummaryOpenReportCore();
        private string deathSummaryOpenReport { get { return deathSummaryOpening.Report; } }

        private bool ForceLocalPlayerDownForSettlement()
        {
            try
            {
                GameManager gm = GameManager.Instance;
                PlayerController player = gm == null ? null : gm.PrimaryPlayer;
                if (player == null || player.healthHaver == null)
                {
                    deathSummaryOpening.DowningNoPlayer();
                    return false;
                }
                if (!player.healthHaver.IsDead)
                {
                    player.healthHaver.ForceSetCurrentHealth(0f);
                    player.healthHaver.Armor = 0f;
                }
                coopLifeReplication.BeginSettlementKneel();
                ApplyLocalDowning(player, true);
                coopLifeReplication.EndSettlementKneel();
                deathSummaryOpening.DowningCompleted(localDowned);
                return localDowned;
            }
            catch (Exception ex)
            {
                coopLifeReplication.EndSettlementKneel();
                deathSummaryOpening.DowningFailed(ex);
                LogBoth("Custom settlement downing failed: " + ex.GetType().Name + " " + ex.Message);
                return false;
            }
        }

        // 兼容旧探针：不再调用原版 `Die`，旧入口只保留为诊断兼容层。
        // 让**本机玩家**走游戏自己的死亡路径：`PlayerController.Die`。这条路径在
        // `COOP_2_PLAYER` 且还有别人活着时走 `HandleCoopDeath`（合作里不结束游戏），
        // 只有"单人模式或全灭"才经 `DoGameOver` 打开结算页——这就是 `DoGameOver` 之后
        // `m_isOpen` 立刻回到 False 的原因（`20260918-145020-555` 实测）。
        // 夹具用它在四人都倒下时触发真实的全灭结算，而不是我们造一个页面出来。
        private bool KillLocalPlayerForDeathPage()
        {
            try
            {
                GameManager gm = GameManager.Instance;
                if (gm == null || gm.PrimaryPlayer == null) { deathSummaryOpening.NativeNoPlayer(); return false; }
                // **不摆弄游戏模式**：全灭判定交给 mod 自己的 `CoopTeamWiped`（四个连上的
                // 槽位都倒着才放行）。之前这里强行设成单机模式是为了让原生走全灭，但那等于
                // 绕开我们自己的玩法判定，而且 `Die` 里的合作分支在单机模式下根本不成立。
                // `Die` 是 protected（原版只在自己内部调它），反射调用同一个方法，
                // 走的仍然是游戏自己那条死亡链，不是我们另起一条。
                // **先把血扣光**：`CoopPlayerDeathPrefix` 的倒地分支要求 `healthHaver.IsDead` 已经
                // 为真（原版 `Die` 正常是被 `HealthHaver.Die` 调的），直接反射叫 `Die` 只是跑了
                // 那条死亡表现，血量不动、`ApplyLocalDowning` 会直接 return——
                // 实测就是主机一直 `0:upalive`、全灭判据永远不成立（`20260918-151108-474`）。
                PlayerController player = gm.PrimaryPlayer;
                if (player.healthHaver != null && !player.healthHaver.IsDead)
                {
                    player.healthHaver.ForceSetCurrentHealth(0f);
                    player.healthHaver.Armor = 0f;
                }
                MethodInfo die = typeof(PlayerController).GetMethod("Die",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                if (die == null) { deathSummaryOpening.NativeMethodMissing(); return false; }
                die.Invoke(player, new object[] { Vector2.zero });
                deathSummaryOpening.NativeDieCompleted();
                return true;
            }
            catch (Exception ex)
            {
                // 反射调用的异常外面永远包着 `TargetInvocationException`，它自己的 `Message` 是
                // 一句没有信息量的通用话。**真正的原因在 `InnerException` 里**，不把它打出来就
                // 只能看到 "Exception has been thrown by the target of an invocation."
                // （实测 `r1-20260918-194507-253`：三个客户端都只有这一句，无从下手）。
                Exception cause = ex is TargetInvocationException && ex.InnerException != null
                    ? ex.InnerException : ex;
                deathSummaryOpening.NativeDieFailed(ex, cause);
                LogBoth("Death page die() failed on this end: " + cause.GetType().Name + " "
                    + cause.Message + (char)10 + cause.StackTrace);
                return false;
            }
        }

        // 结算页关掉之后把游戏类型还原：这个字段不只是给结算页看的（它会改合作玩法判定），
        // 开着不还原就是在动游戏状态，而不是只动我们自己的显示。
        private void RestoreDeathSummaryGameType()
        {
            if (!deathSummaryState.deathSummarySavedGameTypeSet) return;
            deathSummaryState.deathSummarySavedGameTypeSet = false;
            GameManager gm = GameManager.Instance;
            if (gm == null) return;
            // 顺序也要对：**先还原游戏类型，再撤掉第二玩家**。反过来的话，撤掉之后、还原之前
            // 又是一个"合作模式但没有第二玩家"的窗口，刚好在 `Die` 那条路径上就会 NRE。
            gm.CurrentGameType = deathSummaryState.deathSummarySavedGameType;
            if (deathSummaryState.deathSummarySecondarySet) { NativeSecondaryPlayer.SetValue(gm, null); deathSummaryState.deathSummarySecondarySet = false; }
        }

        // `GameManager.m_secondaryPlayer` 是私有字段，原版自己的 getter 只认 CoopCultist，
        // 四人局里永远解析不出来，所以只能直接写它。
        private static readonly FieldInfo NativeSecondaryPlayer = typeof(GameManager).GetField(
            "m_secondaryPlayer", BindingFlags.Instance | BindingFlags.NonPublic);

        // 第二个玩家取谁：按 `AllPlayers` 里第一个不是主玩家的。
        private static PlayerController DeathSummarySecondPlayer(GameManager gm)
        {
            try
            {
                PlayerController[] players = gm.AllPlayers;
                if (players == null) return null;
                for (int i = 0; i < players.Length; i++)
                {
                    if (players[i] == null) continue;
                    if (!players[i].IsPrimaryPlayer) return players[i];
                }
            }
            catch (Exception) { }
            return null;
        }

        private void UnbindDeathSummary(string reason)
        {
            if (!deathSummaryPages.Unbind()) return;
            deathSummaryState.deathSummaryArrangedSlot = -1;
            deathSummaryState.deathSummaryArrangedCount = -1;
            deathSummaryState.deathSummaryArrangedRenderer = null;
            deathSummaryState.deathSummaryBoundPage = "";
            deathSummaryReport = "unbound(" + reason + ")";
        }
    }
}
