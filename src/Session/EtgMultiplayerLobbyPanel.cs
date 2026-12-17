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

    // 组队页沿用主菜单 dfGUI 控件与焦点链，左侧房主设置，右侧四个席位。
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
        private dfButton networkMidRunJoinButton;
        private dfButton networkFriendlyGoopButton;
        private dfButton networkLanCopyButton;
        private dfButton networkLanSwitchButton;
        private bool steamBoardControlsBuilt;
        // 单设备预览：cfgDebugFakeJoin 打开后 F7/F8 增减假人格子（只改显示，不进会话）。
        private int steamBoardFakeCount;

        private LobbyFrame ruleCard;
        private dfLabel ruleChallenge;

        private sealed class LobbyPanelState
        {
            // 每格是一张带框卡片：Fill 盖住原字，Edge 是 1 像素描边；顶上有槽位色和「重连中」标签。
            public LobbyFrame[] steamBoardCards;
            public dfTextureSprite[] steamBoardSlotStrip;
            public dfTextureSprite[] steamBoardChipBg;
            public dfLabel[] steamBoardChipText;
            public float lanCopyFeedbackUntil;
            public bool steamBoardUsingFallback;

            public LobbyFrame ruleDialogFrame;
            public dfLabel ruleTitle, rulePlayers, rulePreset, ruleSummary, rulePreview, ruleDraftPreview;
            public dfButton rulePrevious, ruleNext, ruleCustom, ruleCancel, ruleApply, ruleReset;
            public readonly dfButton[] ruleChecks = new dfButton[3], ruleTabs = new dfButton[4],
                ruleLoads = new dfButton[3], ruleMinus = new dfButton[6], rulePlus = new dfButton[6];
            public dfPanel ruleDialog;
            public RunDifficultyRules ruleDraft;
            public DifficultyPresetId ruleTemplate;
            public int rulePage;
            public RuleStep[][] rulePages;
        }

        private readonly LobbyPanelState lobbyPanelState = new LobbyPanelState();
        // ruleNames 留在插件上，后续初始化器也留在这里，保持原始构造次序。
        private readonly dfLabel[] ruleNames = new dfLabel[6], ruleValues = new dfLabel[6];
        private readonly byte[] ruleBits = { RunDifficultyRules.FlagScaleByPlayers,
            RunDifficultyRules.FlagEnhancedBoss, RunDifficultyRules.FlagElites };
        private readonly LobbyNavigation ruleNavigation = new LobbyNavigation();

        private static RunDifficultyRules RuleTemplate(DifficultyPresetId id, RunDifficultyRules source)
        {
            RunDifficultyRules result = RunDifficultyRules.CreatePreset(id);
            result.ChallengeMode = source.ChallengeMode;
            result.Flags |= (byte)(source.Flags & (RunDifficultyRules.FlagRainbow |
                RunDifficultyRules.FlagTurbo | RunDifficultyRules.FlagBlessedHint));
            return result;
        }

        private void ChangeRulePreset(int direction)
        {
            int current = GetAuthoritativeLobbyDifficultyPresetCode();
            int index = current == (int)DifficultyPresetId.Custom ? (direction < 0 ? 2 : 0)
                : (current + direction + 3) % 3;
            TryCommitHostLobbyDifficulty(RuleTemplate((DifficultyPresetId)index, GetAuthoritativeLobbyDifficultyRules()));
        }

        private void EnsureRuleCard()
        {
            ruleCard = LobbyMakeFrame(networkMenu, "EtgmDungeonRules", UiTheme.Border, UiTheme.Band, true);
            lobbyPanelState.ruleTitle = CreateNetworkMenuLabel("EtgmRuleTitle");
            lobbyPanelState.rulePlayers = CreateNetworkMenuLabel("EtgmRulePlayers");
            lobbyPanelState.rulePlayers.TextAlignment = TextAlignment.Right;
            lobbyPanelState.rulePrevious = CreateNetworkMenuButton("EtgmRulePrevious", delegate { ChangeRulePreset(-1); });
            lobbyPanelState.ruleNext = CreateNetworkMenuButton("EtgmRuleNext", delegate { ChangeRulePreset(1); });
            lobbyPanelState.rulePrevious.Text = "<";
            lobbyPanelState.ruleNext.Text = ">";
            lobbyPanelState.rulePreset = CreateNetworkMenuLabel("EtgmRulePreset");
            lobbyPanelState.rulePreset.TextAlignment = TextAlignment.Center;
            lobbyPanelState.rulePreset.VerticalAlignment = dfVerticalAlignment.Middle;
            lobbyPanelState.ruleCustom = CreateNetworkMenuButton("EtgmRuleCustom", delegate
            {
                lobbyPanelState.ruleDraft = GetAuthoritativeLobbyDifficultyRules();
                lobbyPanelState.ruleTemplate = lobbyPanelState.ruleDraft.ClassifyPreset();
                if (lobbyPanelState.ruleTemplate == DifficultyPresetId.Custom) lobbyPanelState.ruleTemplate = DifficultyPresetId.Normal;
                lobbyPanelState.rulePage = 0;
                lobbyPanelState.ruleDialog.IsVisible = true;
                lobbyPanelState.ruleDialog.BringToFront();
                dfGUIManager.PushModal(lobbyPanelState.ruleDialog);
                LayoutMenuPresentation();
                lobbyPanelState.ruleTabs[0].Focus();
            });
            lobbyPanelState.ruleSummary = CreateNetworkMenuLabel("EtgmRuleSummary");
            for (int i = 0; i < lobbyPanelState.ruleChecks.Length; ++i)
            {
                byte bit = ruleBits[i];
                lobbyPanelState.ruleChecks[i] = CreateNetworkMenuButton("EtgmRuleCheck" + i, delegate
                {
                    RunDifficultyRules rules = GetAuthoritativeLobbyDifficultyRules();
                    rules.SetFlag(bit, !rules.HasFlag(bit));
                    TryCommitHostLobbyDifficulty(rules.NormalizedForLobby());
                });
            }
            networkLobbyNavigation.BoardAnchor = networkSteamStartButton;
            networkLobbyNavigation.BoardActions = new List<dfControl> { lobbyPanelState.rulePrevious, lobbyPanelState.ruleNext, lobbyPanelState.ruleCustom,
                lobbyPanelState.ruleChecks[0], lobbyPanelState.ruleChecks[1], lobbyPanelState.ruleChecks[2] };
            ruleChallenge = CreateNetworkMenuLabel("EtgmRuleChallenge");
            ruleChallenge.VerticalAlignment = dfVerticalAlignment.Middle;
            lobbyPanelState.rulePreview = CreateNetworkMenuLabel("EtgmRulePreview");
            ShowRuleCard(false);
            EnsureRuleDialog();
        }

        private void ShowRuleCard(bool show)
        {
            LobbyShowFrame(ruleCard, show);
            lobbyPanelState.ruleTitle.IsVisible = lobbyPanelState.rulePlayers.IsVisible = lobbyPanelState.rulePreset.IsVisible = lobbyPanelState.ruleSummary.IsVisible =
                ruleChallenge.IsVisible = lobbyPanelState.rulePreview.IsVisible = show;
            foreach (dfControl action in networkLobbyNavigation.BoardActions) action.IsVisible = show;
        }

        private static string RuleHpPreview(RunDifficultyRules rules, int n)
        {
            string hp = MenuText("Mob HP ×", "普通小怪生命 ×") + rules.ComputeEffectiveMobHpMultiplier(n).ToString("0.00##")
                + MenuText(" · Unjammed boss HP ×", " · 未黑化 Boss 生命 ×")
                + rules.ComputeEffectiveBossHpMultiplier(n).ToString("0.00##");
            return EtgMultiplayerMod.DifficultyScalingPolicy.ShouldForceJamBoss(true, rules)
                ? hp + MenuText(" · All main bosses jammed", " · 全部正式 Boss 强制黑化") : hp;
        }

        private static string RuleBlankPreview(DifficultyPresetId preset)
        {
            return preset == DifficultyPresetId.Hard || preset == DifficultyPresetId.Hell
                ? MenuText("Regular blanks per boss: 2 (2P) or 1 (3-4P) each. Elder Blank exempt",
                    "Boss 战普通空响每人上限：2 人局 2 次，3-4 人局 1 次；远古空响弹除外")
                : MenuText("No cap on regular blanks", "普通空响不限次");
        }

        private void TickRuleCard()
        {
            ShowRuleCard(true);
            bool ready = HasReceivedAuthoritativeLobbyDifficulty();
            bool edit = CanLocalHostEditLobbyDifficulty();
            int n = GetLobbyPreviewPlayerCount();
            RunDifficultyRules r = GetAuthoritativeLobbyDifficultyRules();
            string sync = MenuText("Syncing...", "同步中...");
            lobbyPanelState.ruleTitle.Text = MenuText("ROOM SETTINGS", "房间设置");
            lobbyPanelState.rulePlayers.Text = n + MenuText(" / 4 players", " / 4 人");
            lobbyPanelState.rulePrevious.IsEnabled = lobbyPanelState.ruleNext.IsEnabled = edit;
            lobbyPanelState.ruleCustom.Text = edit ? MenuText("Custom rules", "自定义规则") : MenuText("View rules", "查看规则");
            lobbyPanelState.rulePreset.Text = ready ? FormatDifficultyPresetLabel(r.PresetId) : sync;
            lobbyPanelState.ruleSummary.Text = !ready ? sync : MenuText("Rescue ", "救援 ")
                + ((n > 2 ? r.TeamRescueMs : r.DuoRescueMs) / 1000f).ToString("0.#")
                + MenuText("s   /   Shells ", " 秒   /   弹壳 ") + r.ShellBudgetBps / 100 + "%"
                + MenuText("   /   Shared keys", "   /   普通钥匙共享");
            ruleChallenge.Text = !ready ? sync : r.ChallengeMode == 2 ? MenuText("Double", "双倍")
                : r.ChallengeMode == 1 ? MenuText("Standard", "标准") : MenuText("Off", "关闭");
            lobbyPanelState.rulePreview.Text = ready ? RuleHpPreview(r, n) + "\n" + RuleBlankPreview((DifficultyPresetId)r.PresetId) : "";
            if (!lobbyPanelState.ruleDialog.IsVisible) return;
            if (!dfGUIManager.ModalStackContainsControl(lobbyPanelState.ruleDialog)) { CloseRuleDialog(false); return; }
            // TickNativeNetworkMenu 稍后复用本帧的消费标记，避免一次取消连退两层。
            if (dfGUIManager.GetModalControl() == lobbyPanelState.ruleDialog && (Input.GetKeyDown(KeyCode.Escape)
                || (BraveInput.PlayerlessInstance != null && BraveInput.PlayerlessInstance.ActiveActions != null
                    && BraveInput.PlayerlessInstance.ActiveActions.CancelAction.WasPressed)))
            {
                panelEscapeConsumedFrame = Time.frameCount;
                CloseRuleDialog(true);
            }
        }

        private void LayoutRuleCard(float w, float h, float s)
        {
            LobbyLayout page = new LobbyLayout(w, h);
            float top = LobbyHeader + LobbyGap;
            float x = LobbyMargin + LobbyGap, width = page.LeftWidth - 2 * LobbyGap;
            float half = (width - LobbyGap) / 2;
            LobbyPlaceFrame(ruleCard, LobbyMargin, top, page.LeftWidth, page.Bottom - top, s);
            LobbyPlace(lobbyPanelState.ruleTitle, x, top + 12, half, 32, s);
            LobbyHeading(lobbyPanelState.ruleTitle, 22);
            LobbyPlace(lobbyPanelState.rulePlayers, x + half + LobbyGap, top + 12, half, 32, s);
            LobbyLabelStyle(lobbyPanelState.rulePlayers, 18);
            LobbyPlace(lobbyPanelState.rulePrevious, x, 278, 52, LobbyRow, s);
            LobbyPlace(lobbyPanelState.rulePreset, x + 52, 278, half - 104, LobbyRow, s);
            LobbyHeading(lobbyPanelState.rulePreset, 21);
            LobbyPlace(lobbyPanelState.ruleNext, x + half - 52, 278, 52, LobbyRow, s);
            LobbyPlace(lobbyPanelState.ruleCustom, x + half + LobbyGap, 278, half, LobbyRow, s);
            LobbyActionStyle(lobbyPanelState.rulePrevious, LobbyButtonKind.Secondary);
            LobbyActionStyle(lobbyPanelState.ruleNext, LobbyButtonKind.Secondary);
            LobbyActionStyle(lobbyPanelState.ruleCustom, LobbyButtonKind.Secondary);
            bool ready = HasReceivedAuthoritativeLobbyDifficulty();
            bool edit = CanLocalHostEditLobbyDifficulty();
            RunDifficultyRules rules = GetAuthoritativeLobbyDifficultyRules();
            float cell = (width - 2 * LobbyGap) / 3;
            for (int i = 0; i < lobbyPanelState.ruleChecks.Length; i++)
            {
                LobbyPlace(lobbyPanelState.ruleChecks[i], x + i * (cell + LobbyGap), 328, cell, LobbyRow, s);
                SetLobbyCheck(lobbyPanelState.ruleChecks[i], !ready ? LobbyCheckState.Pending :
                    rules.HasFlag(ruleBits[i]) ? LobbyCheckState.Checked : LobbyCheckState.Unchecked,
                    i == 0 ? MenuText("Scaling", "人数平衡") : i == 1 ? MenuText("Boss boost", "强化 Boss")
                    : MenuText("Elites", "精英敌人"), edit);
            }
            LobbyPlace(menuFieldTitle, x, 386, 180, 28, s);
            LobbyHeading(menuFieldTitle, 18);
            menuFieldTitle.Text = MenuText("Challenge", "挑战模式");
            // 此区域同时是 LayoutLobbyChallengeChoices 后置挂钩的锚点。
            LobbyPlace(ruleChallenge, x + 192, 378, width - 192, LobbyRow, s);
            LobbyLabelStyle(ruleChallenge, 18);
            LobbyPlace(lobbyPanelState.ruleSummary, x, 426, width, 26, s);
            LobbyLabelStyle(lobbyPanelState.ruleSummary, 16);
            LobbyPlace(lobbyPanelState.rulePreview, x, 454, width, 52, s);
            LobbyLabelStyle(lobbyPanelState.rulePreview, 16);
            lobbyPanelState.rulePreview.Color = LobbySky;
            if (lobbyPanelState.ruleDialog.IsVisible) LayoutRuleDialog(w, h, s);
        }

        private enum RuleUnit { Switch, Percent, Time, Number, Revive }

        private sealed class RuleStep
        {
            public readonly string English, Chinese;
            public readonly int Min, Max, Step;
            public readonly RuleUnit Unit;
            public readonly Func<int> Read;
            public readonly Action<int> Write;

            public RuleStep(string en, string zh, int min, int max, int step, RuleUnit unit,
                Func<int> read, Action<int> write)
            {
                English = en; Chinese = zh;
                Min = min; Max = max; Step = step; Unit = unit;
                Read = read; Write = write;
            }

            public int Value()
            {
                int v = Read();
                return Unit == RuleUnit.Revive && v == RunDifficultyRules.BossReviveVanillaSentinel ? 0 : v;
            }

            public string Format(int v)
            {
                if (Unit == RuleUnit.Switch) return v == 0 ? MenuText("Off", "关") : MenuText("On", "开");
                if (Unit == RuleUnit.Percent) return v / 100 + "%";
                if (Unit == RuleUnit.Time) return (v / 1000f).ToString("0.#") + MenuText(" s", " 秒");
                if (Unit == RuleUnit.Revive && v == 0) return MenuText("Vanilla", "原样");
                return v.ToString();
            }
        }

        // 原样只允许 255/255；任一项离开原样时另一项从 1 起步。
        private void SetBossReviveValue(bool armor, int value)
        {
            if (value == 0)
                lobbyPanelState.ruleDraft.BossReviveHalfHearts = lobbyPanelState.ruleDraft.BossReviveArmor = RunDifficultyRules.BossReviveVanillaSentinel;
            else
            {
                if (lobbyPanelState.ruleDraft.BossReviveArmor == RunDifficultyRules.BossReviveVanillaSentinel)
                    lobbyPanelState.ruleDraft.BossReviveHalfHearts = lobbyPanelState.ruleDraft.BossReviveArmor = 1;
                if (armor) lobbyPanelState.ruleDraft.BossReviveArmor = (byte)value;
                else lobbyPanelState.ruleDraft.BossReviveHalfHearts = (byte)value;
            }
        }

        private void StepRule(int row, int direction)
        {
            RuleStep item = lobbyPanelState.rulePages[lobbyPanelState.rulePage][row];
            item.Write(Mathf.Clamp(item.Value() + direction * item.Step, item.Min, item.Max));
        }

        private dfButton RuleDialogButton(string name, MouseEventHandler click)
        {
            dfButton button = lobbyPanelState.ruleDialog.AddControl<LobbyMenuButton>();
            button.name = "EtgmRule" + name;
            button.Font = networkMainMenu.NewGameButton.Font;
            button.Pivot = dfPivotPoint.TopLeft;
            button.AutoSize = false;
            button.IsInteractive = button.CanFocus = true;
            button.Click += click;
            LobbyButtonStyle(button, networkAddressInput.Atlas, "input-fill", LobbyButtonKind.Secondary);
            return button;
        }

        private dfLabel RuleDialogLabel(string name)
        {
            dfLabel label = lobbyPanelState.ruleDialog.AddControl<dfLabel>();
            label.name = "EtgmRule" + name;
            LabelFont.Apply(label, networkMainMenu.NewGameButton.Font);
            label.Pivot = dfPivotPoint.TopLeft;
            label.VerticalAlignment = dfVerticalAlignment.Middle;
            LobbyLabelStyle(label, 18);
            return label;
        }

        private void EnsureRuleDialog()
        {
            lobbyPanelState.rulePages = new RuleStep[][]
            {
                new RuleStep[]
                {
                    new RuleStep("Player scaling", "人数动态平衡", 0, 1, 1, RuleUnit.Switch,
                        () => lobbyPanelState.ruleDraft.HasFlag(RunDifficultyRules.FlagScaleByPlayers) ? 1 : 0,
                        v => lobbyPanelState.ruleDraft.SetFlag(RunDifficultyRules.FlagScaleByPlayers, v != 0)),
                    new RuleStep("Mob HP", "小怪生命", 5000, 30000, 500, RuleUnit.Percent,
                        () => lobbyPanelState.ruleDraft.MobHpBps,
                        v => lobbyPanelState.ruleDraft.MobHpBps = (ushort)v),
                    new RuleStep("Boss HP", "Boss 生命", 5000, 30000, 500, RuleUnit.Percent,
                        () => lobbyPanelState.ruleDraft.BossHpBps,
                        v => lobbyPanelState.ruleDraft.BossHpBps = (ushort)v)
                },
                new RuleStep[]
                {
                    new RuleStep("Mob movement speed", "小怪移速", 7500, 15000, 500, RuleUnit.Percent,
                        () => lobbyPanelState.ruleDraft.MobMoveBps,
                        v => lobbyPanelState.ruleDraft.MobMoveBps = (ushort)v),
                    new RuleStep("Mob attack rate", "小怪攻击频率", 7500, 15000, 500, RuleUnit.Percent,
                        () => lobbyPanelState.ruleDraft.MobAttackRateBps,
                        v => lobbyPanelState.ruleDraft.MobAttackRateBps = (ushort)v),
                    new RuleStep("Mob shot speed", "小怪弹速", 8000, 12000, 500, RuleUnit.Percent,
                        () => lobbyPanelState.ruleDraft.MobShotSpeedBps,
                        v => lobbyPanelState.ruleDraft.MobShotSpeedBps = (ushort)v),
                    new RuleStep("Boss attack interval", "Boss 攻击间隔", 8000, 12000, 500, RuleUnit.Percent,
                        () => lobbyPanelState.ruleDraft.BossIntervalBps,
                        v => lobbyPanelState.ruleDraft.BossIntervalBps = (ushort)v),
                    new RuleStep("Enhanced bosses", "强化 Boss", 0, 1, 1, RuleUnit.Switch,
                        () => lobbyPanelState.ruleDraft.HasFlag(RunDifficultyRules.FlagEnhancedBoss) ? 1 : 0,
                        v => lobbyPanelState.ruleDraft.SetFlag(RunDifficultyRules.FlagEnhancedBoss, v != 0))
                },
                new RuleStep[]
                {
                    new RuleStep("Extra mob jam chance (pp)", "小怪额外黑化（百分点）", 0, 100, 1, RuleUnit.Number,
                        () => lobbyPanelState.ruleDraft.MobJamPp,
                        v => lobbyPanelState.ruleDraft.MobJamPp = (byte)v),
                    new RuleStep("Extra boss jam chance (pp)", "Boss 额外黑化（百分点）", 0, 100, 1, RuleUnit.Number,
                        () => lobbyPanelState.ruleDraft.BossJamPp,
                        v => lobbyPanelState.ruleDraft.BossJamPp = (byte)v),
                    new RuleStep("Force jam eligible bosses", "适配 Boss 强制黑化", 0, 1, 1, RuleUnit.Switch,
                        () => lobbyPanelState.ruleDraft.HasFlag(RunDifficultyRules.FlagForceJamEligibleBoss) ? 1 : 0,
                        v => lobbyPanelState.ruleDraft.SetFlag(RunDifficultyRules.FlagForceJamEligibleBoss, v != 0)),
                    new RuleStep("Elite enemies", "精英敌人", 0, 1, 1, RuleUnit.Switch,
                        () => lobbyPanelState.ruleDraft.HasFlag(RunDifficultyRules.FlagElites) ? 1 : 0,
                        v => lobbyPanelState.ruleDraft.SetFlag(RunDifficultyRules.FlagElites, v != 0))
                },
                new RuleStep[]
                {
                    new RuleStep("Rescue (2 players)", "双人救援时间", 2000, 6000, 500, RuleUnit.Time,
                        () => lobbyPanelState.ruleDraft.DuoRescueMs,
                        v => lobbyPanelState.ruleDraft.DuoRescueMs = (ushort)v),
                    new RuleStep("Rescue (3–4 players)", "三至四人救援时间", 2000, 6000, 500, RuleUnit.Time,
                        () => lobbyPanelState.ruleDraft.TeamRescueMs,
                        v => lobbyPanelState.ruleDraft.TeamRescueMs = (ushort)v),
                    new RuleStep("Rescue: half-hearts", "现场复活（半心数）", 1, 4, 1, RuleUnit.Number,
                        () => lobbyPanelState.ruleDraft.RescueHalfHearts,
                        v => lobbyPanelState.ruleDraft.RescueHalfHearts = (byte)v),
                    new RuleStep("Rescue: armor", "现场复活（护甲）", 1, 4, 1, RuleUnit.Number,
                        () => lobbyPanelState.ruleDraft.RescueArmor,
                        v => lobbyPanelState.ruleDraft.RescueArmor = (byte)v),
                    new RuleStep("Post-boss: half-hearts", "战后复活（半心数）", 0, 4, 1, RuleUnit.Revive,
                        () => lobbyPanelState.ruleDraft.BossReviveHalfHearts,
                        v => SetBossReviveValue(false, v)),
                    new RuleStep("Post-boss: armor", "战后复活（护甲）", 0, 4, 1, RuleUnit.Revive,
                        () => lobbyPanelState.ruleDraft.BossReviveArmor,
                        v => SetBossReviveValue(true, v))
                }
            };
            lobbyPanelState.ruleDialog = networkMenu.AddControl<dfPanel>();
            lobbyPanelState.ruleDialog.name = "EtgmRuleDialog";
            lobbyPanelState.ruleDialog.BackgroundSprite = "";
            lobbyPanelState.ruleDialog.Pivot = dfPivotPoint.TopLeft;
            lobbyPanelState.ruleDialogFrame = LobbyMakeFrame(lobbyPanelState.ruleDialog, "EtgmRuleDialogFrame", UiTheme.Brass, UiTheme.Band, true);
            List<dfControl> order = new List<dfControl>();
            for (int i = 0; i < lobbyPanelState.ruleTabs.Length; i++)
            {
                int tab = i;
                lobbyPanelState.ruleTabs[i] = RuleDialogButton("Tab" + i, delegate { lobbyPanelState.rulePage = tab; });
                order.Add(lobbyPanelState.ruleTabs[i]);
            }
            for (int i = 0; i < ruleNames.Length; i++)
            {
                int row = i;
                ruleNames[i] = RuleDialogLabel("Name" + i);
                ruleValues[i] = RuleDialogLabel("Value" + i);
                ruleValues[i].TextAlignment = TextAlignment.Center;
                lobbyPanelState.ruleMinus[i] = RuleDialogButton("Minus" + i, delegate { StepRule(row, -1); });
                lobbyPanelState.rulePlus[i] = RuleDialogButton("Plus" + i, delegate { StepRule(row, 1); });
                lobbyPanelState.ruleMinus[i].Text = "-";
                lobbyPanelState.rulePlus[i].Text = "+";
                order.Add(lobbyPanelState.ruleMinus[i]);
                order.Add(lobbyPanelState.rulePlus[i]);
            }
            lobbyPanelState.ruleDraftPreview = RuleDialogLabel("DraftPreview");
            lobbyPanelState.ruleDraftPreview.Color = LobbySky;
            for (int i = 0; i < lobbyPanelState.ruleLoads.Length; i++)
            {
                DifficultyPresetId preset = (DifficultyPresetId)i;
                lobbyPanelState.ruleLoads[i] = RuleDialogButton("Load" + i, delegate
                {
                    lobbyPanelState.ruleTemplate = preset;
                    lobbyPanelState.ruleDraft = RuleTemplate(preset, lobbyPanelState.ruleDraft);
                });
                order.Add(lobbyPanelState.ruleLoads[i]);
            }
            lobbyPanelState.ruleReset = RuleDialogButton("Reset", delegate { lobbyPanelState.ruleDraft = RuleTemplate(lobbyPanelState.ruleTemplate, lobbyPanelState.ruleDraft); });
            lobbyPanelState.ruleCancel = RuleDialogButton("Cancel", delegate { CloseRuleDialog(true); });
            lobbyPanelState.ruleApply = RuleDialogButton("Apply", delegate
            {
                if (TryCommitHostLobbyDifficulty(lobbyPanelState.ruleDraft.NormalizedForLobby(), true)) CloseRuleDialog(true);
            });
            LobbyButtonStyle(lobbyPanelState.ruleApply, networkAddressInput.Atlas, "input-fill", LobbyButtonKind.Primary);
            order.Add(lobbyPanelState.ruleReset);
            order.Add(lobbyPanelState.ruleCancel);
            order.Add(lobbyPanelState.ruleApply);
            ruleNavigation.Reset(order);
            lobbyPanelState.ruleDialog.IsVisible = false;
        }

        private void CloseRuleDialog(bool returnFocus)
        {
            if (dfGUIManager.GetModalControl() == lobbyPanelState.ruleDialog) dfGUIManager.PopModal();
            lobbyPanelState.ruleDialog.IsVisible = false;
            lobbyPanelState.ruleDraft = default(RunDifficultyRules);
            if (returnFocus) lobbyPanelState.ruleCustom.Focus();
        }

        private void LayoutRuleDialog(float w, float h, float s)
        {
            bool edit = CanLocalHostEditLobbyDifficulty();
            bool ready = HasReceivedAuthoritativeLobbyDifficulty();
            if (!edit) lobbyPanelState.ruleDraft = GetAuthoritativeLobbyDifficultyRules();
            LobbyPlace(lobbyPanelState.ruleDialog, (w - 960) / 2, (h - 540) / 2, 960, 540, s);
            LobbyPlaceFrame(lobbyPanelState.ruleDialogFrame, 0, 0, 960, 540, s);
            lobbyPanelState.ruleTabs[0].Text = MenuText("Players & HP", "人数与生命");
            lobbyPanelState.ruleTabs[1].Text = MenuText("Move & Attack", "移动与攻击");
            lobbyPanelState.ruleTabs[2].Text = MenuText("Jam & Elites", "黑化与精英");
            lobbyPanelState.ruleTabs[3].Text = MenuText("Down & Rescue", "倒地与救援");
            for (int i = 0; i < lobbyPanelState.ruleTabs.Length; i++)
            {
                LobbyPlace(lobbyPanelState.ruleTabs[i], 24 + 230 * i, 20, 222, 46, s);
                LobbyButtonStyle(lobbyPanelState.ruleTabs[i], networkAddressInput.Atlas, "input-fill",
                    i == lobbyPanelState.rulePage ? LobbyButtonKind.Selected : LobbyButtonKind.Secondary);
            }
            RuleStep[] page = lobbyPanelState.rulePages[lobbyPanelState.rulePage];
            for (int i = 0; i < ruleNames.Length; i++)
            {
                bool visible = i < page.Length;
                ruleNames[i].IsVisible = ruleValues[i].IsVisible = lobbyPanelState.ruleMinus[i].IsVisible = lobbyPanelState.rulePlus[i].IsVisible = visible;
                if (!visible) continue;
                RuleStep item = page[i];
                int v = item.Value();
                float y = 80 + 50 * i;
                LobbyPlace(ruleNames[i], 36, y, 528, 42, s);
                LobbyPlace(lobbyPanelState.ruleMinus[i], 580, y, 68, 42, s);
                LobbyPlace(ruleValues[i], 648, y, 208, 42, s);
                LobbyPlace(lobbyPanelState.rulePlus[i], 856, y, 68, 42, s);
                ruleNames[i].Text = MenuText(item.English, item.Chinese);
                ruleValues[i].Text = ready ? item.Format(v) : "...";
                bool focusPlus = edit && v == item.Min && lobbyPanelState.ruleMinus[i].HasFocus;
                bool focusMinus = edit && v == item.Max && lobbyPanelState.rulePlus[i].HasFocus;
                lobbyPanelState.ruleMinus[i].IsEnabled = edit && v > item.Min;
                lobbyPanelState.rulePlus[i].IsEnabled = edit && v < item.Max;
                if (focusPlus) lobbyPanelState.rulePlus[i].Focus();
                if (focusMinus) lobbyPanelState.ruleMinus[i].Focus();
            }
            int n = GetLobbyPreviewPlayerCount();
            LobbyPlace(lobbyPanelState.ruleDraftPreview, 36, 382, 888, 66, s);
            DifficultyPresetId draftPreset = lobbyPanelState.ruleDraft.ClassifyPreset();
            lobbyPanelState.ruleDraftPreview.Text = !ready ? MenuText("Syncing...", "同步中...") :
                FormatDifficultyPresetLabel((byte)draftPreset) + " · " + n + MenuText("P · ", " 人 · ")
                + RuleBlankPreview(draftPreset) + "\n" + RuleHpPreview(lobbyPanelState.ruleDraft, n);
            for (int i = 0; i < lobbyPanelState.ruleLoads.Length; ++i)
            {
                lobbyPanelState.ruleLoads[i].IsVisible = lobbyPanelState.ruleLoads[i].IsEnabled = edit;
                lobbyPanelState.ruleLoads[i].Text = MenuText("Load ", "载入") + FormatDifficultyPresetLabel((byte)i);
                LobbyPlace(lobbyPanelState.ruleLoads[i], 24 + 154 * i, 466, 146, 48, s);
            }
            lobbyPanelState.ruleReset.Text = MenuText("Restore preset", "恢复预设");
            lobbyPanelState.ruleCancel.Text = edit ? MenuText("Cancel", "取消") : MenuText("Close", "关闭");
            lobbyPanelState.ruleApply.Text = MenuText("Apply", "应用");
            lobbyPanelState.ruleReset.IsVisible = lobbyPanelState.ruleReset.IsEnabled = lobbyPanelState.ruleApply.IsVisible = lobbyPanelState.ruleApply.IsEnabled = edit;
            LobbyPlace(lobbyPanelState.ruleReset, 486, 466, 180, 48, s);
            LobbyPlace(lobbyPanelState.ruleCancel, edit ? 684 : 814, 466, 122, 48, s);
            LobbyPlace(lobbyPanelState.ruleApply, 814, 466, 122, 48, s);
            ruleNavigation.Refresh(lobbyPanelState.ruleDialog);
        }

        private void EnsureSteamBoardControls()
        {
            if (steamBoardControlsBuilt || networkMenu == null) return;
            steamBoardControlsBuilt = true;
            teamRoomNotice = CreateNetworkMenuLabel("EtgmTeamNotice");
            teamRoomNotice.IsVisible = false;
            // 复制房间号：房间号 19 位数字没法口述/手抄，一键进系统剪贴板（Win32 优先）。
            networkSteamCopyButton = CreateNetworkMenuButton("EtgmSteamCopy", delegate
            {
                if (networkMenuView != NetworkMenuView.Steam || !TeamRoomOpen()) return;
                ScanFoyerLanAddresses();
                string address = SteamHasLobby ? steamLobby.CurrentLobbyId
                    : IsClient ? ipField : foyerLanAddresses.Count > 0 ? foyerLanAddresses[foyerLanIndex] + ":" + boundPort : "";
                if (address.Length > 0 && ClipboardBridge.SetText(address))
                    steamBoardCopyFeedbackUntil = Time.unscaledTime + 2f;
            });
            networkLanCopyButton = CreateNetworkMenuButton("EtgmLanCopy", delegate
            {
                if (networkMenuView != NetworkMenuView.Steam || !TeamRoomOpen()) return;
                ScanFoyerLanAddresses();
                string lanAddr = foyerLanAddresses.Count > 0 ? foyerLanAddresses[foyerLanIndex] + ":" + boundPort : "";
                if (lanAddr.Length > 0 && ClipboardBridge.SetText(lanAddr))
                    lobbyPanelState.lanCopyFeedbackUntil = Time.unscaledTime + 2f;
            });
            networkLanCopyButton.IsVisible = false;
            networkLanSwitchButton = CreateNetworkMenuButton("EtgmLanSwitch", delegate
            {
                if (networkMenuView != NetworkMenuView.Steam || !TeamRoomOpen()) return;
                ScanFoyerLanAddresses();
                if (foyerLanAddresses.Count > 1)
                {
                    foyerLanIndex = (foyerLanIndex + 1) % foyerLanAddresses.Count;
                    lobbyPanelState.lanCopyFeedbackUntil = 0f;
                }
            });
            networkLanSwitchButton.IsVisible = false;
            EnsureMidRunJoinButton();
            EnsureRuleCard();
            steamBoardSlotBg = new dfTextureSprite[SteamLobbySession.Capacity];
            steamBoardSlotIcon = new dfTextureSprite[SteamLobbySession.Capacity];
            steamBoardSlotName = new dfLabel[SteamLobbySession.Capacity];
            steamBoardSlotRole = new dfLabel[SteamLobbySession.Capacity];
            lobbyPanelState.steamBoardCards = new LobbyFrame[SteamLobbySession.Capacity];
            lobbyPanelState.steamBoardSlotStrip = new dfTextureSprite[SteamLobbySession.Capacity];
            lobbyPanelState.steamBoardChipBg = new dfTextureSprite[SteamLobbySession.Capacity];
            lobbyPanelState.steamBoardChipText = new dfLabel[SteamLobbySession.Capacity];
            for (int slot = 0; slot < SteamLobbySession.Capacity; slot++)
            {
                // 占用格的“盖字底”：旧素材格子里印着“等待玩家加入...”原字，有人进来时要先用底色盖掉再叠名字；
                // 现在整格是一张带框卡片（底色 SurfaceRaised + 1 像素描边 + 四角铆钉），底色仍是 steamBoardSlotBg。
                LobbyFrame card = LobbyMakeFrame(networkMenu, "EtgmBoardCard" + slot, UiTheme.Border,
                    UiTheme.SurfaceRaised, true);
                LobbyShowFrame(card, false);
                lobbyPanelState.steamBoardCards[slot] = card;
                steamBoardSlotBg[slot] = card.Fill;
                dfTextureSprite strip = LobbyImage(networkMenu, "EtgmBoardSlotStrip" + slot,
                    Texture2D.whiteTexture, UiTheme.Border);
                strip.IsVisible = false;
                lobbyPanelState.steamBoardSlotStrip[slot] = strip;
                dfTextureSprite chipBg = LobbyImage(networkMenu, "EtgmBoardSlotChipBg" + slot,
                    Texture2D.whiteTexture, UiTheme.Sky);
                chipBg.IsVisible = false;
                lobbyPanelState.steamBoardChipBg[slot] = chipBg;
                dfLabel chipText = CreateNetworkMenuLabel("EtgmBoardSlotChip" + slot);
                chipText.WordWrap = false;
                chipText.TextAlignment = TextAlignment.Center;
                chipText.VerticalAlignment = dfVerticalAlignment.Middle;
                chipText.IsVisible = false;
                lobbyPanelState.steamBoardChipText[slot] = chipText;
                dfTextureSprite icon = networkMenu.AddControl<dfTextureSprite>();
                icon.name = "EtgmBoardSlotIcon" + slot;
                icon.IsInteractive = icon.CanFocus = false;
                icon.IsVisible = false;
                icon.Size = new Vector2(20f, 20f);
                steamBoardSlotIcon[slot] = icon;
                dfLabel name = CreateNetworkMenuLabel("EtgmBoardSlotName" + slot);
                name.WordWrap = false;
                name.TextAlignment = TextAlignment.Center;
                name.VerticalAlignment = dfVerticalAlignment.Middle;
                name.IsVisible = false;
                steamBoardSlotName[slot] = name;
                dfLabel role = CreateNetworkMenuLabel("EtgmBoardSlotRole" + slot);
                role.WordWrap = false;
                role.IsVisible = false;
                steamBoardSlotRole[slot] = role;
            }
        }

        private void EnsureMidRunJoinButton()
        {
            if (networkMidRunJoinButton != null || networkMenu == null) return;
            networkMidRunJoinButton = CreateNetworkMenuButton("EtgmMidRunJoin", delegate
            {
                bool onBoard = networkMenuView == NetworkMenuView.Steam && TeamRoomOpen();
                bool onSetup = networkMenuView == NetworkMenuView.SteamCreate
                    || networkMenuView == NetworkMenuView.Choose;
                if (!onBoard && !onSetup) return;
                ToggleAllowMidRunJoin();
            });
            networkMidRunJoinButton.IsVisible = false;
            if (networkFriendlyGoopButton == null)
            {
                networkFriendlyGoopButton = CreateNetworkMenuButton("EtgmFriendlyGoop", delegate
                {
                    if (networkMenuView != NetworkMenuView.Steam || !TeamRoomOpen()) return;
                    ToggleFriendlyGoopDamageRule();
                });
                networkFriendlyGoopButton.IsVisible = false;
            }
        }

        private void HideSteamBoardControls()
        {
            if (lobbyPanelState.ruleDialog != null)
            {
                CloseRuleDialog(false);
                ShowRuleCard(false);
            }
            if (teamRoomNotice != null) teamRoomNotice.IsVisible = false;
            if (networkMidRunJoinButton != null && networkMenuView != NetworkMenuView.SteamCreate
                && networkMenuView != NetworkMenuView.Choose)
                networkMidRunJoinButton.IsVisible = false;
            if (networkFriendlyGoopButton != null) networkFriendlyGoopButton.IsVisible = false;
            if (networkLanCopyButton != null) networkLanCopyButton.IsVisible = false;
            if (networkLanSwitchButton != null) networkLanSwitchButton.IsVisible = false;
            lobbyPanelState.steamBoardUsingFallback = false;
            if (steamBoardSlotBg != null)
                for (int slot = 0; slot < steamBoardSlotBg.Length; slot++)
                    if (steamBoardSlotBg[slot] != null) steamBoardSlotBg[slot].IsVisible = false;
            if (lobbyPanelState.steamBoardCards != null)
                foreach (LobbyFrame card in lobbyPanelState.steamBoardCards) LobbyShowFrame(card, false);
            if (lobbyPanelState.steamBoardSlotStrip != null)
                foreach (dfTextureSprite strip in lobbyPanelState.steamBoardSlotStrip)
                    if (strip != null) strip.IsVisible = false;
            if (lobbyPanelState.steamBoardChipBg != null)
                foreach (dfTextureSprite chip in lobbyPanelState.steamBoardChipBg)
                    if (chip != null) chip.IsVisible = false;
            if (lobbyPanelState.steamBoardChipText != null)
                foreach (dfLabel chip in lobbyPanelState.steamBoardChipText)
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
            TickRuleCard();
            bool dualStackHost = !IsClient && SteamHasLobby && UsesUdpTransport;
            if (networkSteamCopyButton != null)
                networkSteamCopyButton.Text = Time.unscaledTime < steamBoardCopyFeedbackUntil
                    ? MenuText("COPIED", "已复制")
                    : SteamHasLobby ? MenuText("COPY ROOM ID", "复制房间号") : MenuText("COPY ADDRESS", "复制连接地址");
            if (networkLanCopyButton != null)
            {
                networkLanCopyButton.IsVisible = dualStackHost;
                networkLanCopyButton.IsEnabled = dualStackHost;
                networkLanCopyButton.Text = Time.unscaledTime < lobbyPanelState.lanCopyFeedbackUntil
                    ? MenuText("LAN COPIED", "已复制 IP") : MenuText("COPY LAN IP", "复制局域网地址");
            }
            if (networkLanSwitchButton != null)
            {
                if (dualStackHost && !foyerLanScanned) ScanFoyerLanAddresses();
                bool showSwitch = dualStackHost && foyerLanAddresses.Count > 1;
                networkLanSwitchButton.IsVisible = showSwitch;
                networkLanSwitchButton.IsEnabled = showSwitch;
                networkLanSwitchButton.Text = MenuText("NIC (", "网卡 (")
                    + (foyerLanIndex + 1) + "/" + Mathf.Max(1, foyerLanAddresses.Count) + ")";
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
                    ? MenuText("SELECT CHARACTER", "进入选角")
                    : MenuText("WAITING FOR HOST", "等待房主进入选角");
                networkSteamStartButton.IsEnabled = host && !teamEntryCommitted && LobbyAdmissionsClear();
            }
            networkSteamHostButton.Text = SteamHasLobby
                ? MenuText("INVITE", "邀请好友") : MenuText("SWITCH LAN IP", "切换局域网地址");
            networkSteamHostButton.IsEnabled = SteamHasLobby || foyerLanAddresses.Count > 1;
            networkSteamHostButton.IsVisible = SteamHasLobby || !IsClient;
            networkSteamJoinButton.Text = Time.unscaledTime < teamLeaveConfirmUntil
                ? MenuText("CONFIRM LEAVE", "确认退出")
                : hosting && !IsClient ? MenuText("DISBAND TEAM", "解散队伍") : MenuText("LEAVE TEAM", "离开队伍");
        }

        private void LayoutSteamBoard(LobbyLayout page, float w, Vector2 screen, float s)
        {
            // w 是扣除右上时钟与角标后的顶栏右界。
            LobbyPlace(networkSteamJoinButton, w - 366, LobbyTopActionY(LobbyScreenScale(s, screen.y, Screen.height)),
                220, 44, s);
            LobbyActionStyle(networkSteamJoinButton, LobbyButtonKind.Danger, "icon_exit");
            float x = LobbyMargin + LobbyGap, width = page.LeftWidth - 2 * LobbyGap;
            float half = (width - LobbyGap) / 2;
            LobbyPlace(menuVisibilityTitle, x, 166, SteamHasLobby ? 180 : width, 28, s);
            LobbyHeading(menuVisibilityTitle, 18);
            menuVisibilityTitle.Text = SteamHasLobby ? MenuText("Visibility", "房间可见性")
                : MenuText("LAN  /  Join by IP", "局域网  /  使用 IP 加入");
            networkSteamPublicButton.IsVisible = networkSteamFriendsButton.IsVisible = SteamHasLobby;
            if (SteamHasLobby)
            {
                float segment = (width - 192 - 8) / 2;
                LobbyPlace(networkSteamPublicButton, x + 192, 158, segment, LobbyRow, s);
                LobbyPlace(networkSteamFriendsButton, x + 200 + segment, 158, segment, LobbyRow, s);
                SetVisibilitySegments(SteamVisibilityChangeAvailable());
            }
            networkFriendlyGoopButton.IsVisible = true;
            LobbyPlace(networkFriendlyGoopButton, x, 214, half, LobbyRow, s);
            SetLobbyCheck(networkFriendlyGoopButton, !HasReceivedAuthoritativeLobbyDifficulty() ? LobbyCheckState.Pending
                : FoyerLobbyRules.FriendlyGoopDamageAllowed(lobbyRules) ? LobbyCheckState.Checked : LobbyCheckState.Unchecked,
                MenuText("Friendly goop damage", "友方火毒伤害"), CanLocalHostEditLobbyDifficulty());
            networkMidRunJoinButton.IsVisible = !IsClient && (hosting || SteamIsHostSide());
            if (networkMidRunJoinButton.IsVisible)
            {
                LobbyPlace(networkMidRunJoinButton, x + half + LobbyGap, 214, half, LobbyRow, s);
                SetLobbyCheck(networkMidRunJoinButton, allowMidRunJoin ? LobbyCheckState.Checked : LobbyCheckState.Unchecked,
                    MenuText("Mid-run join", "允许中途加入"), !teamEntryCommitted);
            }
            LobbyPlaceRaw(menuDivider, x * s, 267 * s, width * s, LobbyLine(s));
            LayoutRuleCard(page.Width, page.Height, s);
            LobbyPlace(networkSteamStatus, x, 510, width, 44, s);
            LobbyLabelStyle(networkSteamStatus, 16);
            networkSteamStatus.WordWrap = true;
            LobbyPlace(teamRoomNotice, x, 558, width, page.Bottom - LobbyGap - 558, s);
            LobbyLabelStyle(teamRoomNotice, 16);
            teamRoomNotice.WordWrap = true;
            teamRoomNotice.Color = LobbyCoral;

            float rightX = page.RightX + LobbyGap, rightWidth = page.RightWidth - 2 * LobbyGap;
            LobbyPlaceFrame(menuDetailFrame, page.RightX, LobbyHeader + LobbyGap, page.RightWidth,
                page.Bottom - LobbyHeader - LobbyGap, s);
            LobbyPlace(menuGateCaption, rightX, 118, rightWidth, 32, s);
            menuGateCaption.Text = MenuText("SQUAD", "小队席位");
            LobbyHeading(menuGateCaption, 22);
            UpdateSteamBoardSlots(page, s);
            float toolsY = page.Bottom - LobbyGap - LobbyRow;
            float inviteWidth = networkLanSwitchButton.IsVisible ? (rightWidth - LobbyGap) / 2 : rightWidth;
            LobbyPlace(networkSteamHostButton, rightX, toolsY, inviteWidth, LobbyRow, s);
            LobbyActionStyle(networkSteamHostButton, LobbyButtonKind.Secondary,
                SteamHasLobby ? "icon_invite" : "icon_ip");
            if (networkLanSwitchButton.IsVisible)
            {
                LobbyPlace(networkLanSwitchButton, rightX + inviteWidth + LobbyGap, toolsY, inviteWidth, LobbyRow, s);
                LobbyActionStyle(networkLanSwitchButton, LobbyButtonKind.Secondary, "icon_ip");
            }
            LobbyPlace(networkSteamCopyButton, LobbyMargin, page.FooterY, 216, LobbyAction, s);
            LobbyActionStyle(networkSteamCopyButton, LobbyButtonKind.Secondary, "icon_copy");
            if (networkLanCopyButton.IsVisible)
            {
                LobbyPlace(networkLanCopyButton, LobbyMargin + 216 + LobbyGap, page.FooterY, 230, LobbyAction, s);
                LobbyActionStyle(networkLanCopyButton, LobbyButtonKind.Secondary, "icon_ip");
            }
        }

        // 右卡四席按卡片宽度伸缩，最下方为邀请 / 网卡操作保留一行。
        private void UpdateSteamBoardSlots(LobbyLayout page, float s)
        {
            if (networkMenu == null || steamBoardSlotBg == null) return;
            LobbyBoardEntry[] entries = TeamRoomEntries();
            lobbyPanelState.steamBoardUsingFallback = false;
            if (networkSteamMembers != null) networkSteamMembers.IsVisible = false;
            float cellW = (page.RightWidth - 2 * LobbyGap) * s;
            for (int slot = 0; slot < steamBoardSlotBg.Length; slot++)
            {
                LobbyBoardEntry entry = entries != null && slot < entries.Length
                    ? entries[slot] : default(LobbyBoardEntry);
                dfTextureSprite icon = steamBoardSlotIcon[slot];
                dfLabel name = steamBoardSlotName[slot];
                dfLabel role = steamBoardSlotRole[slot];
                float x = (page.RightX + LobbyGap) * s;
                float y = (160f + slot * 98f) * s;
                // 卡片 = SurfaceRaised 底 + 1 像素 Border 描边；本机玩家的卡描边换成黄铜，空位用更暗的 Surface。
                LobbyFrame card = lobbyPanelState.steamBoardCards != null && slot < lobbyPanelState.steamBoardCards.Length ? lobbyPanelState.steamBoardCards[slot] : null;
                if (card != null)
                {
                    LobbyShowFrame(card, true);
                    LobbyPlaceFrame(card, x / s, y / s, cellW / s, 88f, s);
                    LobbyFrameColors(card, entry.Present && entry.Self ? UiTheme.Brass : UiTheme.Border,
                        entry.Present ? UiTheme.SurfaceRaised : UiTheme.Surface);
                }
                // 顶上一条槽位色（空位是暗线；重连保留的席位压暗，与结算页的离线卡同做法）。
                dfTextureSprite strip = lobbyPanelState.steamBoardSlotStrip != null ? lobbyPanelState.steamBoardSlotStrip[slot] : null;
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
                dfTextureSprite chipBg = lobbyPanelState.steamBoardChipBg != null ? lobbyPanelState.steamBoardChipBg[slot] : null;
                dfLabel chipText = lobbyPanelState.steamBoardChipText != null ? lobbyPanelState.steamBoardChipText[slot] : null;
                if (chipBg != null && chipText != null)
                {
                    chipBg.IsVisible = chipText.IsVisible = chip;
                    if (chip)
                    {
                        chipBg.RelativePosition = new Vector3(x + cellW - 72f * s, y + 14f * s, 0f);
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
