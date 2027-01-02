using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace EtgMultiplayer
{
    using KickTarget = EtgMultiplayer.EtgMultiplayerPlugin.KickTarget;
    using LobbyBoardPort = EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort;
    using LobbyFrame = EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort.Frame;
    using LobbyButtonKind = EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort.ButtonKind;
    using LobbyCheckState = EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort.CheckState;
    using NetworkMenuView = EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort.View;
    using RuleStep = EtgMultiplayer.EtgMultiplayerPlugin.RuleStep;
    using RuleUnit = EtgMultiplayer.EtgMultiplayerPlugin.RuleUnit;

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
        internal string SteamId;
        internal int LanSlot;
    }

    internal sealed class LobbyBoardPresentation
    {
        private sealed class MemberActions
        {
            internal dfButton Kick, Confirm, Cancel;
            internal KickTarget Target;
        }

        private readonly MemberActions[] memberActions = new MemberActions[SteamLobbySession.Capacity];
        private KickTarget pendingMemberKick;

        internal void ClearMemberControls()
        {
            pendingMemberKick = default(KickTarget);
            Array.Clear(memberActions, 0, memberActions.Length);
        }

        internal void AddMemberControls(List<dfControl> controls)
        {
            foreach (MemberActions actions in memberActions)
            {
                controls.Add(actions.Kick);
                controls.Add(actions.Confirm);
                controls.Add(actions.Cancel);
            }
        }

        private RuleSlider[] ruleSliders;
        private string copiedRoomId; // 复制 LAN 地址时为 null。
        private string copiedClientHostAddress;
        private int copiedLanIndex;
        internal string ClientHostAddress = "";

        private sealed class RuleSlider
        {
            internal readonly dfSlider Control;
            private RuleStep target;

            internal RuleSlider(dfSlider control)
            {
                Control = control;
                control.StepSize = control.ScrollSize = 1;
                control.ValueChanged += delegate(dfControl sender, float index)
                {
                    if (target != null && sender.IsVisible) target.Write(target.Min + (int)index * target.Step);
                };
            }

            internal void Bind(RuleStep item, int value, bool editable)
            {
                target = null;
                Control.MaxValue = (item.Max - item.Min) / item.Step;
                Control.Value = (value - item.Min) / item.Step;
                Control.IsEnabled = editable;
                if (editable) target = item;
            }
        }

        internal bool SteamBoardActive(LobbyBoardPort boardPort)
        {
            return Foyer.DoMainMenu && boardPort.networkMenuView == NetworkMenuView.Steam
                && boardPort.TeamRoomOpen();
        }

        internal void EnsureRuleCard(LobbyBoardPort boardPort)
        {
            boardPort.ruleCard = LobbyBoardPort.LobbyMakeFrame(boardPort.networkMenu, "EtgmDungeonRules", UiTheme.Border, UiTheme.Band, true);
            boardPort.lobbyPanelState.ruleTitle = boardPort.CreateNetworkMenuLabel("EtgmRuleTitle");
            boardPort.lobbyPanelState.rulePlayers = boardPort.CreateNetworkMenuLabel("EtgmRulePlayers");
            boardPort.lobbyPanelState.rulePlayers.TextAlignment = TextAlignment.Right;
            boardPort.lobbyPanelState.rulePrevious = boardPort.CreateNetworkMenuButton("EtgmRulePrevious", delegate { boardPort.ChangeRulePreset(-1); });
            boardPort.lobbyPanelState.ruleNext = boardPort.CreateNetworkMenuButton("EtgmRuleNext", delegate { boardPort.ChangeRulePreset(1); });
            boardPort.lobbyPanelState.rulePrevious.Text = "<";
            boardPort.lobbyPanelState.ruleNext.Text = ">";
            boardPort.lobbyPanelState.rulePreset = boardPort.CreateNetworkMenuLabel("EtgmRulePreset");
            boardPort.lobbyPanelState.rulePreset.TextAlignment = TextAlignment.Center;
            boardPort.lobbyPanelState.rulePreset.VerticalAlignment = dfVerticalAlignment.Middle;
            boardPort.lobbyPanelState.ruleCustom = boardPort.CreateNetworkMenuButton("EtgmRuleCustom", delegate { OpenRuleDialog(boardPort); });
            boardPort.lobbyPanelState.ruleSummary = boardPort.CreateNetworkMenuLabel("EtgmRuleSummary");
            for (int i = 0; i < boardPort.lobbyPanelState.ruleChecks.Length; ++i)
            {
                byte bit = boardPort.ruleBits[i];
                boardPort.lobbyPanelState.ruleChecks[i] = boardPort.CreateNetworkMenuButton("EtgmRuleCheck" + i, delegate
                {
                    boardPort.ToggleLobbyDifficultyFlag(bit);
                });
            }
            boardPort.networkLobbyNavigation.BoardAnchor = boardPort.networkSteamStartButton;
            boardPort.networkLobbyNavigation.BoardActions = new List<dfControl> { boardPort.lobbyPanelState.rulePrevious, boardPort.lobbyPanelState.ruleNext, boardPort.lobbyPanelState.ruleCustom,
                boardPort.lobbyPanelState.ruleChecks[0], boardPort.lobbyPanelState.ruleChecks[1], boardPort.lobbyPanelState.ruleChecks[2] };
            boardPort.ruleChallenge = boardPort.CreateNetworkMenuLabel("EtgmRuleChallenge");
            boardPort.ruleChallenge.VerticalAlignment = dfVerticalAlignment.Middle;
            boardPort.lobbyPanelState.rulePreview = boardPort.CreateNetworkMenuLabel("EtgmRulePreview");
            ShowRuleCard(boardPort, false);
            EnsureRuleDialog(boardPort);
        }

        internal void ShowRuleCard(LobbyBoardPort boardPort, bool show)
        {
            LobbyBoardPort.LobbyShowFrame(boardPort.ruleCard, show);
            boardPort.lobbyPanelState.ruleTitle.IsVisible = boardPort.lobbyPanelState.rulePlayers.IsVisible = boardPort.lobbyPanelState.rulePreset.IsVisible = boardPort.lobbyPanelState.ruleSummary.IsVisible =
                boardPort.ruleChallenge.IsVisible = boardPort.lobbyPanelState.rulePreview.IsVisible = show;
            foreach (dfControl action in boardPort.networkLobbyNavigation.BoardActions) action.IsVisible = show;
        }

        internal static string RuleHpPreview(RunDifficultyRules rules, int n)
        {
            string hp = LobbyBoardPort.MenuText("Mob HP ×", "普通小怪生命 ×") + rules.ComputeEffectiveMobHpMultiplier(n).ToString("0.00##")
                + LobbyBoardPort.MenuText(" · Unjammed boss HP ×", " · 未黑化 Boss 生命 ×")
                + rules.ComputeEffectiveBossHpMultiplier(n).ToString("0.00##");
            return EtgMultiplayerMod.DifficultyScalingPolicy.ShouldForceJamBoss(true, rules)
                ? hp + LobbyBoardPort.MenuText(" · All main bosses jammed", " · 全部正式 Boss 强制黑化") : hp;
        }

        internal static string RuleBlankPreview(DifficultyPresetId preset)
        {
            return preset == DifficultyPresetId.Hard || preset == DifficultyPresetId.Hell
                ? LobbyBoardPort.MenuText("Regular blanks per boss: 2 (2P) or 1 (3-4P) each. Elder Blank exempt",
                    "Boss 战普通空响每人上限：2 人局 2 次，3-4 人局 1 次；远古空响弹除外")
                : LobbyBoardPort.MenuText("No cap on regular blanks", "普通空响不限次");
        }

        internal void TickRuleCard(LobbyBoardPort boardPort)
        {
            ShowRuleCard(boardPort, true);
            var difficulty = boardPort.Difficulty;
            bool ready = difficulty.Ready;
            bool edit = difficulty.Editable;
            int n = boardPort.GetLobbyPreviewPlayerCount();
            RunDifficultyRules r = difficulty.Rules;
            string sync = LobbyBoardPort.MenuText("Syncing...", "同步中...");
            boardPort.lobbyPanelState.ruleTitle.Text = LobbyBoardPort.MenuText("ROOM SETTINGS", "房间设置");
            boardPort.lobbyPanelState.rulePlayers.Text = n + LobbyBoardPort.MenuText(" / 4 players", " / 4 人");
            boardPort.lobbyPanelState.rulePrevious.IsEnabled = boardPort.lobbyPanelState.ruleNext.IsEnabled = edit;
            boardPort.lobbyPanelState.ruleCustom.Text = edit ? LobbyBoardPort.MenuText("Custom rules", "自定义规则") : LobbyBoardPort.MenuText("View rules", "查看规则");
            boardPort.lobbyPanelState.rulePreset.Text = ready ? boardPort.FormatDifficultyPresetLabel(r.PresetId) : sync;
            boardPort.lobbyPanelState.ruleSummary.Text = !ready ? sync : LobbyBoardPort.MenuText("Rescue ", "救援 ")
                + ((n > 2 ? r.TeamRescueMs : r.DuoRescueMs) / 1000f).ToString("0.#")
                + LobbyBoardPort.MenuText("s   /   Shells ", " 秒   /   弹壳 ") + r.ShellBudgetBps / 100 + "%"
                + LobbyBoardPort.MenuText("   /   Shared keys", "   /   普通钥匙共享");
            boardPort.ruleChallenge.Text = !ready ? sync : r.ChallengeMode == 2 ? LobbyBoardPort.MenuText("Double", "双倍")
                : r.ChallengeMode == 1 ? LobbyBoardPort.MenuText("Standard", "标准") : LobbyBoardPort.MenuText("Off", "关闭");
            boardPort.lobbyPanelState.rulePreview.Text = ready ? RuleHpPreview(r, n) + "\n" + RuleBlankPreview((DifficultyPresetId)r.PresetId) : "";
            if (!boardPort.lobbyPanelState.ruleDialog.IsVisible) return;
            if (!dfGUIManager.ModalStackContainsControl(boardPort.lobbyPanelState.ruleDialog)) { CloseRuleDialog(boardPort, false); return; }
            // TickNativeNetworkMenu 稍后复用本帧的消费标记，避免一次取消连退两层。
            if (dfGUIManager.GetModalControl() == boardPort.lobbyPanelState.ruleDialog && (Input.GetKeyDown(KeyCode.Escape)
                || (BraveInput.PlayerlessInstance != null && BraveInput.PlayerlessInstance.ActiveActions != null
                    && BraveInput.PlayerlessInstance.ActiveActions.CancelAction.WasPressed)))
            {
                boardPort.lobbyPanelInput.ConsumeEscape(Time.frameCount);
                CloseRuleDialog(boardPort, true);
            }
        }

        internal void LayoutRuleCard(LobbyBoardPort boardPort, float w, float h, float s)
        {
            LobbyLayout page = new LobbyLayout(w, h);
            float top = LobbyMetrics.LobbyHeader + LobbyMetrics.LobbyGap;
            float x = LobbyMetrics.LobbyMargin + LobbyMetrics.LobbyGap, width = page.LeftWidth - 2 * LobbyMetrics.LobbyGap;
            float half = (width - LobbyMetrics.LobbyGap) / 2;
            LobbyBoardPort.LobbyPlaceFrame(boardPort.ruleCard, LobbyMetrics.LobbyMargin, top, page.LeftWidth, page.Bottom - top, s);
            LobbyBoardPort.LobbyPlace(boardPort.lobbyPanelState.ruleTitle, x, top + 12, half, 32, s);
            LobbyBoardPort.LobbyHeading(boardPort.lobbyPanelState.ruleTitle, 22);
            LobbyBoardPort.LobbyPlace(boardPort.lobbyPanelState.rulePlayers, x + half + LobbyMetrics.LobbyGap, top + 12, half, 32, s);
            LobbyBoardPort.LobbyLabelStyle(boardPort.lobbyPanelState.rulePlayers, 18);
            LobbyBoardPort.LobbyPlace(boardPort.lobbyPanelState.rulePrevious, x, 278, 52, LobbyMetrics.LobbyRow, s);
            LobbyBoardPort.LobbyPlace(boardPort.lobbyPanelState.rulePreset, x + 52, 278, half - 104, LobbyMetrics.LobbyRow, s);
            LobbyBoardPort.LobbyHeading(boardPort.lobbyPanelState.rulePreset, 21);
            LobbyBoardPort.LobbyPlace(boardPort.lobbyPanelState.ruleNext, x + half - 52, 278, 52, LobbyMetrics.LobbyRow, s);
            LobbyBoardPort.LobbyPlace(boardPort.lobbyPanelState.ruleCustom, x + half + LobbyMetrics.LobbyGap, 278, half, LobbyMetrics.LobbyRow, s);
            boardPort.LobbyActionStyle(boardPort.lobbyPanelState.rulePrevious, LobbyButtonKind.Secondary);
            boardPort.LobbyActionStyle(boardPort.lobbyPanelState.ruleNext, LobbyButtonKind.Secondary);
            boardPort.LobbyActionStyle(boardPort.lobbyPanelState.ruleCustom, LobbyButtonKind.Secondary);
            var difficulty = boardPort.Difficulty;
            float cell = (width - 2 * LobbyMetrics.LobbyGap) / 3;
            for (int i = 0; i < boardPort.lobbyPanelState.ruleChecks.Length; i++)
            {
                LobbyBoardPort.LobbyPlace(boardPort.lobbyPanelState.ruleChecks[i], x + i * (cell + LobbyMetrics.LobbyGap), 328, cell, LobbyMetrics.LobbyRow, s);
                boardPort.SetLobbyCheck(boardPort.lobbyPanelState.ruleChecks[i], !difficulty.Ready ? LobbyCheckState.Pending :
                    difficulty.Rules.HasFlag(boardPort.ruleBits[i]) ? LobbyCheckState.Checked : LobbyCheckState.Unchecked,
                    i == 0 ? LobbyBoardPort.MenuText("Scaling", "人数平衡") : i == 1 ? LobbyBoardPort.MenuText("Boss boost", "强化 Boss")
                    : LobbyBoardPort.MenuText("Elites", "精英敌人"), difficulty.Editable);
            }
            LobbyBoardPort.LobbyPlace(boardPort.menuFieldTitle, x, 386, 180, 28, s);
            LobbyBoardPort.LobbyHeading(boardPort.menuFieldTitle, 18);
            boardPort.menuFieldTitle.Text = LobbyBoardPort.MenuText("Challenge", "挑战模式");
            // 此区域同时是 LayoutLobbyChallengeChoices 后置挂钩的锚点。
            LobbyBoardPort.LobbyPlace(boardPort.ruleChallenge, x + 192, 378, width - 192, LobbyMetrics.LobbyRow, s);
            LobbyBoardPort.LobbyLabelStyle(boardPort.ruleChallenge, 18);
            LobbyBoardPort.LobbyPlace(boardPort.lobbyPanelState.ruleSummary, x, 426, width, 26, s);
            LobbyBoardPort.LobbyLabelStyle(boardPort.lobbyPanelState.ruleSummary, 16);
            LobbyBoardPort.LobbyPlace(boardPort.lobbyPanelState.rulePreview, x, 454, width, 52, s);
            LobbyBoardPort.LobbyLabelStyle(boardPort.lobbyPanelState.rulePreview, 16);
            boardPort.lobbyPanelState.rulePreview.Color = LobbyBoardPort.LobbySky;
            if (boardPort.lobbyPanelState.ruleDialog.IsVisible) LayoutRuleDialog(boardPort, w, h, s);
        }

        // 原样只允许 255/255；任一项离开原样时另一项从 1 起步。
        internal void SetBossReviveValue(LobbyBoardPort boardPort, bool armor, int value)
        {
            if (value == 0)
                boardPort.lobbyPanelState.ruleDraft.BossReviveHalfHearts = boardPort.lobbyPanelState.ruleDraft.BossReviveArmor = RunDifficultyRules.BossReviveVanillaSentinel;
            else
            {
                if (boardPort.lobbyPanelState.ruleDraft.BossReviveArmor == RunDifficultyRules.BossReviveVanillaSentinel)
                    boardPort.lobbyPanelState.ruleDraft.BossReviveHalfHearts = boardPort.lobbyPanelState.ruleDraft.BossReviveArmor = 1;
                if (armor) boardPort.lobbyPanelState.ruleDraft.BossReviveArmor = (byte)value;
                else boardPort.lobbyPanelState.ruleDraft.BossReviveHalfHearts = (byte)value;
            }
        }

        internal void StepRule(LobbyBoardPort boardPort, int row, int direction)
        {
            RuleStep item = boardPort.lobbyPanelState.rulePages[boardPort.lobbyPanelState.rulePage][row];
            item.Write(Mathf.Clamp(item.Value() + direction * item.Step, item.Min, item.Max));
        }

        internal dfButton RuleDialogButton(LobbyBoardPort boardPort, string name, MouseEventHandler click)
        {
            dfButton button = boardPort.lobbyPanelState.ruleDialog.AddControl<LobbyMenuButton>();
            button.name = "EtgmRule" + name;
            button.Font = boardPort.networkMainMenu.NewGameButton.Font;
            button.Pivot = dfPivotPoint.TopLeft;
            button.AutoSize = false;
            button.IsInteractive = button.CanFocus = true;
            button.Click += click;
            LobbyBoardPort.LobbyButtonStyle(button, boardPort.networkAddressInput.Atlas, "input-fill", LobbyButtonKind.Secondary);
            return button;
        }

        internal dfLabel RuleDialogLabel(LobbyBoardPort boardPort, string name)
        {
            dfLabel label = boardPort.lobbyPanelState.ruleDialog.AddControl<dfLabel>();
            label.name = "EtgmRule" + name;
            LabelFont.Apply(label, boardPort.networkMainMenu.NewGameButton.Font);
            label.Pivot = dfPivotPoint.TopLeft;
            label.VerticalAlignment = dfVerticalAlignment.Middle;
            LobbyBoardPort.LobbyLabelStyle(label, 18);
            return label;
        }

        private static dfSprite SliderPart(dfSlider slider, dfPivotPoint pivot, Color32 color, Color32 disabled)
        {
            dfSprite part = slider.AddControl<dfSprite>();
            part.Atlas = slider.Atlas;
            part.SpriteName = slider.BackgroundSprite;
            part.IsInteractive = part.CanFocus = false;
            part.Pivot = pivot;
            part.Color = color;
            part.DisabledColor = disabled;
            return part;
        }

        internal void EnsureRuleDialog(LobbyBoardPort boardPort)
        {
            boardPort.lobbyPanelState.rulePages = new RuleStep[][]
            {
                new RuleStep[]
                {
                    new RuleStep("Player scaling", "人数动态平衡", 0, 1, 1, RuleUnit.Switch,
                        delegate { return boardPort.lobbyPanelState.ruleDraft.HasFlag(RunDifficultyRules.FlagScaleByPlayers) ? 1 : 0; },
                        delegate(int v) { boardPort.lobbyPanelState.ruleDraft.SetFlag(RunDifficultyRules.FlagScaleByPlayers, v != 0); }),
                    new RuleStep("Mob HP", "小怪生命", 5000, 30000, 500, RuleUnit.Percent,
                        delegate { return boardPort.lobbyPanelState.ruleDraft.MobHpBps; },
                        delegate(int v) { boardPort.lobbyPanelState.ruleDraft.MobHpBps = (ushort)v; }),
                    new RuleStep("Boss HP", "Boss 生命", 5000, 30000, 500, RuleUnit.Percent,
                        delegate { return boardPort.lobbyPanelState.ruleDraft.BossHpBps; },
                        delegate(int v) { boardPort.lobbyPanelState.ruleDraft.BossHpBps = (ushort)v; })
                },
                new RuleStep[]
                {
                    new RuleStep("Mob movement speed", "小怪移速", 7500, 15000, 500, RuleUnit.Percent,
                        delegate { return boardPort.lobbyPanelState.ruleDraft.MobMoveBps; },
                        delegate(int v) { boardPort.lobbyPanelState.ruleDraft.MobMoveBps = (ushort)v; }),
                    new RuleStep("Mob attack rate", "小怪攻击频率", 7500, 15000, 500, RuleUnit.Percent,
                        delegate { return boardPort.lobbyPanelState.ruleDraft.MobAttackRateBps; },
                        delegate(int v) { boardPort.lobbyPanelState.ruleDraft.MobAttackRateBps = (ushort)v; }),
                    new RuleStep("Enhanced boss attack interval", "强化 Boss 攻击间隔", 8000, 10000, 500, RuleUnit.Percent,
                        delegate { return Math.Min(10000, (int)boardPort.lobbyPanelState.ruleDraft.BossIntervalBps); },
                        delegate(int v) { boardPort.lobbyPanelState.ruleDraft.BossIntervalBps = (ushort)v; }),
                    new RuleStep("Enhanced bosses", "强化 Boss", 0, 1, 1, RuleUnit.Switch,
                        delegate { return boardPort.lobbyPanelState.ruleDraft.HasFlag(RunDifficultyRules.FlagEnhancedBoss) ? 1 : 0; },
                        delegate(int v) { boardPort.lobbyPanelState.ruleDraft.SetFlag(RunDifficultyRules.FlagEnhancedBoss, v != 0); })
                },
                new RuleStep[]
                {
                    new RuleStep("Extra mob jam chance (pp)", "小怪额外黑化（百分点）", 0, 100, 1, RuleUnit.Number,
                        delegate { return boardPort.lobbyPanelState.ruleDraft.MobJamPp; },
                        delegate(int v) { boardPort.lobbyPanelState.ruleDraft.MobJamPp = (byte)v; }),
                    new RuleStep("Extra boss jam chance (pp)", "Boss 额外黑化（百分点）", 0, 100, 1, RuleUnit.Number,
                        delegate { return boardPort.lobbyPanelState.ruleDraft.BossJamPp; },
                        delegate(int v) { boardPort.lobbyPanelState.ruleDraft.BossJamPp = (byte)v; }),
                    new RuleStep("Force jam eligible bosses", "适配 Boss 强制黑化", 0, 1, 1, RuleUnit.Switch,
                        delegate { return boardPort.lobbyPanelState.ruleDraft.HasFlag(RunDifficultyRules.FlagForceJamEligibleBoss) ? 1 : 0; },
                        delegate(int v) { boardPort.lobbyPanelState.ruleDraft.SetFlag(RunDifficultyRules.FlagForceJamEligibleBoss, v != 0); }),
                    new RuleStep("Elite enemies", "精英敌人", 0, 1, 1, RuleUnit.Switch,
                        delegate { return boardPort.lobbyPanelState.ruleDraft.HasFlag(RunDifficultyRules.FlagElites) ? 1 : 0; },
                        delegate(int v) { boardPort.lobbyPanelState.ruleDraft.SetFlag(RunDifficultyRules.FlagElites, v != 0); })
                },
                new RuleStep[]
                {
                    new RuleStep("Rescue (2 players)", "双人救援时间", 2000, 6000, 500, RuleUnit.Time,
                        delegate { return boardPort.lobbyPanelState.ruleDraft.DuoRescueMs; },
                        delegate(int v) { boardPort.lobbyPanelState.ruleDraft.DuoRescueMs = (ushort)v; }),
                    new RuleStep("Rescue (3–4 players)", "三至四人救援时间", 2000, 6000, 500, RuleUnit.Time,
                        delegate { return boardPort.lobbyPanelState.ruleDraft.TeamRescueMs; },
                        delegate(int v) { boardPort.lobbyPanelState.ruleDraft.TeamRescueMs = (ushort)v; }),
                    new RuleStep("Rescue: half-hearts", "现场复活（半心数）", 1, 4, 1, RuleUnit.Number,
                        delegate { return boardPort.lobbyPanelState.ruleDraft.RescueHalfHearts; },
                        delegate(int v) { boardPort.lobbyPanelState.ruleDraft.RescueHalfHearts = (byte)v; }),
                    new RuleStep("Rescue: armor", "现场复活（护甲）", 1, 4, 1, RuleUnit.Number,
                        delegate { return boardPort.lobbyPanelState.ruleDraft.RescueArmor; },
                        delegate(int v) { boardPort.lobbyPanelState.ruleDraft.RescueArmor = (byte)v; }),
                    new RuleStep("Post-boss: half-hearts", "战后复活（半心数）", 0, 4, 1, RuleUnit.Revive,
                        delegate { return boardPort.lobbyPanelState.ruleDraft.BossReviveHalfHearts; },
                        delegate(int v) { SetBossReviveValue(boardPort, false, v); }),
                    new RuleStep("Post-boss: armor", "战后复活（护甲）", 0, 4, 1, RuleUnit.Revive,
                        delegate { return boardPort.lobbyPanelState.ruleDraft.BossReviveArmor; },
                        delegate(int v) { SetBossReviveValue(boardPort, true, v); })
                }
            };
            boardPort.lobbyPanelState.ruleDialog = boardPort.networkMenu.AddControl<dfPanel>();
            boardPort.lobbyPanelState.ruleDialog.name = "EtgmRuleDialog";
            boardPort.lobbyPanelState.ruleDialog.BackgroundSprite = "";
            boardPort.lobbyPanelState.ruleDialog.Pivot = dfPivotPoint.TopLeft;
            boardPort.lobbyPanelState.ruleDialogFrame = LobbyBoardPort.LobbyMakeFrame(boardPort.lobbyPanelState.ruleDialog, "EtgmRuleDialogFrame", UiTheme.Brass, UiTheme.Band, true);
            List<dfControl> order = new List<dfControl>();
            for (int i = 0; i < boardPort.lobbyPanelState.ruleTabs.Length; i++)
            {
                int tab = i;
                boardPort.lobbyPanelState.ruleTabs[i] = RuleDialogButton(boardPort, "Tab" + i, delegate { boardPort.lobbyPanelState.rulePage = tab; });
                order.Add(boardPort.lobbyPanelState.ruleTabs[i]);
            }
            ruleSliders = new RuleSlider[boardPort.ruleNames.Length];
            for (int i = 0; i < boardPort.ruleNames.Length; i++)
            {
                int row = i;
                boardPort.ruleNames[i] = RuleDialogLabel(boardPort, "Name" + i);
                boardPort.ruleValues[i] = RuleDialogLabel(boardPort, "Value" + i);
                boardPort.ruleValues[i].TextAlignment = TextAlignment.Center;
                boardPort.lobbyPanelState.ruleMinus[i] = RuleDialogButton(boardPort, "Minus" + i, delegate { StepRule(boardPort, row, -1); });
                boardPort.lobbyPanelState.rulePlus[i] = RuleDialogButton(boardPort, "Plus" + i, delegate { StepRule(boardPort, row, 1); });
                boardPort.lobbyPanelState.ruleMinus[i].Text = "<";
                boardPort.lobbyPanelState.rulePlus[i].Text = ">";
                dfSlider slider = boardPort.lobbyPanelState.ruleDialog.AddControl<dfSlider>();
                slider.name = "EtgmRuleSlider" + i;
                slider.Atlas = boardPort.networkAddressInput.Atlas;
                slider.BackgroundSprite = "input-fill";
                slider.Color = slider.DisabledColor = UiTheme.Line;
                slider.Orientation = dfControlOrientation.Horizontal;
                slider.Pivot = dfPivotPoint.MiddleLeft;
                slider.HotZoneScale = new Vector2(1.0625f, 4f);
                slider.Progress = SliderPart(slider, dfPivotPoint.TopLeft, UiTheme.Brass, UiTheme.Faint);
                slider.Thumb = SliderPart(slider, dfPivotPoint.MiddleCenter, UiTheme.BrassBright, UiTheme.Muted);
                ruleSliders[i] = new RuleSlider(slider);
                order.Add(boardPort.lobbyPanelState.ruleMinus[i]);
                order.Add(slider);
                order.Add(boardPort.lobbyPanelState.rulePlus[i]);
            }
            boardPort.lobbyPanelState.ruleAttackHint = RuleDialogLabel(boardPort, "AttackHint");
            boardPort.lobbyPanelState.ruleAttackHint.Color = LobbyBoardPort.LobbySky;
            boardPort.lobbyPanelState.ruleDraftPreview = RuleDialogLabel(boardPort, "DraftPreview");
            boardPort.lobbyPanelState.ruleDraftPreview.Color = LobbyBoardPort.LobbySky;
            for (int i = 0; i < boardPort.lobbyPanelState.ruleLoads.Length; i++)
            {
                DifficultyPresetId preset = (DifficultyPresetId)i;
                boardPort.lobbyPanelState.ruleLoads[i] = RuleDialogButton(boardPort, "Load" + i, delegate
                {
                    boardPort.lobbyPanelState.ruleTemplate = preset;
                    boardPort.lobbyPanelState.ruleDraft = boardPort.lobbyPanelState.ruleDraft.WithLobbyPreset(preset);
                });
                order.Add(boardPort.lobbyPanelState.ruleLoads[i]);
            }
            boardPort.lobbyPanelState.ruleReset = RuleDialogButton(boardPort, "Reset", delegate { boardPort.lobbyPanelState.ruleDraft = boardPort.lobbyPanelState.ruleDraft.WithLobbyPreset(boardPort.lobbyPanelState.ruleTemplate); });
            boardPort.lobbyPanelState.ruleCancel = RuleDialogButton(boardPort, "Cancel", delegate { CloseRuleDialog(boardPort, true); });
            boardPort.lobbyPanelState.ruleApply = RuleDialogButton(boardPort, "Apply", delegate { ApplyRuleDraft(boardPort); });
            LobbyBoardPort.LobbyButtonStyle(boardPort.lobbyPanelState.ruleApply, boardPort.networkAddressInput.Atlas, "input-fill", LobbyButtonKind.Primary);
            order.Add(boardPort.lobbyPanelState.ruleReset);
            order.Add(boardPort.lobbyPanelState.ruleCancel);
            order.Add(boardPort.lobbyPanelState.ruleApply);
            boardPort.ruleNavigation.Reset(order);
            boardPort.lobbyPanelState.ruleDialog.IsVisible = false;
        }

        internal void CloseRuleDialog(LobbyBoardPort boardPort, bool returnFocus)
        {
            if (dfGUIManager.GetModalControl() == boardPort.lobbyPanelState.ruleDialog) dfGUIManager.PopModal();
            boardPort.lobbyPanelState.ruleDialog.IsVisible = false;
            boardPort.lobbyPanelState.ruleDraft = default(RunDifficultyRules);
            if (returnFocus) boardPort.lobbyPanelState.ruleCustom.Focus();
        }

        internal void LayoutRuleDialog(LobbyBoardPort boardPort, float w, float h, float s)
        {
            var difficulty = boardPort.Difficulty;
            bool edit = difficulty.Editable;
            bool ready = difficulty.Ready;
            RefreshGuestDraft(boardPort, difficulty);
            LobbyBoardPort.LobbyPlace(boardPort.lobbyPanelState.ruleDialog, (w - 960) / 2, (h - 540) / 2, 960, 540, s);
            LobbyBoardPort.LobbyPlaceFrame(boardPort.lobbyPanelState.ruleDialogFrame, 0, 0, 960, 540, s);
            boardPort.lobbyPanelState.ruleTabs[0].Text = LobbyBoardPort.MenuText("Players & HP", "人数与生命");
            boardPort.lobbyPanelState.ruleTabs[1].Text = LobbyBoardPort.MenuText("Move & Attack", "移动与攻击");
            boardPort.lobbyPanelState.ruleTabs[2].Text = LobbyBoardPort.MenuText("Jam & Elites", "黑化与精英");
            boardPort.lobbyPanelState.ruleTabs[3].Text = LobbyBoardPort.MenuText("Down & Rescue", "倒地与救援");
            for (int i = 0; i < boardPort.lobbyPanelState.ruleTabs.Length; i++)
            {
                LobbyBoardPort.LobbyPlace(boardPort.lobbyPanelState.ruleTabs[i], 24 + 230 * i, 20, 222, 46, s);
                LobbyBoardPort.LobbyButtonStyle(boardPort.lobbyPanelState.ruleTabs[i], boardPort.networkAddressInput.Atlas, "input-fill",
                    i == boardPort.lobbyPanelState.rulePage ? LobbyButtonKind.Selected : LobbyButtonKind.Secondary);
            }
            RuleStep[] page = boardPort.lobbyPanelState.rulePages[boardPort.lobbyPanelState.rulePage];
            for (int i = 0; i < boardPort.ruleNames.Length; i++)
            {
                bool visible = i < page.Length;
                dfSlider slider = ruleSliders[i].Control;
                slider.IsVisible = visible && ready;
                boardPort.ruleNames[i].IsVisible = boardPort.ruleValues[i].IsVisible = boardPort.lobbyPanelState.ruleMinus[i].IsVisible = boardPort.lobbyPanelState.rulePlus[i].IsVisible = visible;
                if (!visible) continue;
                RuleStep item = page[i];
                int v = item.Value();
                float y = 80 + 50 * i;
                LobbyBoardPort.LobbyPlace(boardPort.ruleNames[i], 36, y, 368, 42, s);
                LobbyBoardPort.LobbyPlace(boardPort.ruleValues[i], 404, y, 112, 42, s);
                LobbyBoardPort.LobbyPlace(boardPort.lobbyPanelState.ruleMinus[i], 528, y, 52, 42, s);
                slider.Size = new Vector2(256 * s, 10 * s);
                slider.RelativePosition = new Vector3(598 * s, (y + 16) * s, 0f);
                slider.Thumb.Size = new Vector2(16 * s, 30 * s);
                slider.Thumb.Color = slider.HasFocus || slider.ContainsMouse ? UiTheme.Ink : UiTheme.BrassBright;
                ruleSliders[i].Bind(item, v, ready && edit);
                LobbyBoardPort.LobbyPlace(boardPort.lobbyPanelState.rulePlus[i], 872, y, 52, 42, s);
                boardPort.ruleNames[i].Text = LobbyBoardPort.MenuText(item.English, item.Chinese);
                boardPort.ruleValues[i].Text = ready ? item.Format(v) : "...";
                bool focusPlus = edit && v == item.Min && boardPort.lobbyPanelState.ruleMinus[i].HasFocus;
                bool focusMinus = edit && v == item.Max && boardPort.lobbyPanelState.rulePlus[i].HasFocus;
                boardPort.lobbyPanelState.ruleMinus[i].IsEnabled = edit && v > item.Min;
                boardPort.lobbyPanelState.rulePlus[i].IsEnabled = edit && v < item.Max;
                if (focusPlus) boardPort.lobbyPanelState.rulePlus[i].Focus();
                if (focusMinus) boardPort.lobbyPanelState.ruleMinus[i].Focus();
            }
            int n = boardPort.GetLobbyPreviewPlayerCount();
            dfLabel hint = boardPort.lobbyPanelState.ruleAttackHint;
            hint.IsVisible = boardPort.lobbyPanelState.rulePage == 1;
            if (hint.IsVisible)
            {
                LobbyBoardPort.LobbyPlace(hint, 36, 282, 888, 90, s);
                hint.Text = LobbyBoardPort.MenuText(
                    "Mob shot speed is fixed.\nBoss intervals are unchanged in Turbo or Challenge mode.",
                    "小怪弹速不可调。\n加速或挑战模式下，强化 Boss 攻击间隔不生效。");
            }
            LobbyBoardPort.LobbyPlace(boardPort.lobbyPanelState.ruleDraftPreview, 36, 382, 888, 66, s);
            DifficultyPresetId draftPreset = boardPort.lobbyPanelState.ruleDraft.ClassifyPreset();
            boardPort.lobbyPanelState.ruleDraftPreview.Text = !ready ? LobbyBoardPort.MenuText("Syncing...", "同步中...") :
                boardPort.FormatDifficultyPresetLabel((byte)draftPreset) + " · " + n + LobbyBoardPort.MenuText("P · ", " 人 · ")
                + RuleBlankPreview(draftPreset) + "\n" + RuleHpPreview(boardPort.lobbyPanelState.ruleDraft, n);
            for (int i = 0; i < boardPort.lobbyPanelState.ruleLoads.Length; ++i)
            {
                boardPort.lobbyPanelState.ruleLoads[i].IsVisible = boardPort.lobbyPanelState.ruleLoads[i].IsEnabled = edit;
                boardPort.lobbyPanelState.ruleLoads[i].Text = LobbyBoardPort.MenuText("Load ", "载入") + boardPort.FormatDifficultyPresetLabel((byte)i);
                LobbyBoardPort.LobbyPlace(boardPort.lobbyPanelState.ruleLoads[i], 24 + 154 * i, 466, 146, 48, s);
            }
            boardPort.lobbyPanelState.ruleReset.Text = LobbyBoardPort.MenuText("Restore preset", "恢复预设");
            boardPort.lobbyPanelState.ruleCancel.Text = edit ? LobbyBoardPort.MenuText("Cancel", "取消") : LobbyBoardPort.MenuText("Close", "关闭");
            boardPort.lobbyPanelState.ruleApply.Text = LobbyBoardPort.MenuText("Apply", "应用");
            boardPort.lobbyPanelState.ruleReset.IsVisible = boardPort.lobbyPanelState.ruleReset.IsEnabled = boardPort.lobbyPanelState.ruleApply.IsVisible = boardPort.lobbyPanelState.ruleApply.IsEnabled = edit;
            LobbyBoardPort.LobbyPlace(boardPort.lobbyPanelState.ruleReset, 486, 466, 180, 48, s);
            LobbyBoardPort.LobbyPlace(boardPort.lobbyPanelState.ruleCancel, edit ? 684 : 814, 466, 122, 48, s);
            LobbyBoardPort.LobbyPlace(boardPort.lobbyPanelState.ruleApply, 814, 466, 122, 48, s);
            boardPort.ruleNavigation.Refresh(boardPort.lobbyPanelState.ruleDialog);
        }

        internal void EnsureSteamBoardControls(LobbyBoardPort boardPort)
        {
            if (!boardPort.steamBoardCache.TryBeginBuild(boardPort.networkMenu)) return;
            boardPort.steamBoardCache.InstallNotice(boardPort.CreateNetworkMenuLabel("EtgmTeamNotice"));
            // 复制房间号：房间号 19 位数字没法口述/手抄，一键进系统剪贴板（Win32 优先）。
            boardPort.networkMenuJoinView.InstallCopyButton(boardPort.CreateNetworkMenuButton("EtgmSteamCopy", delegate
            {
                if (boardPort.networkMenuView != NetworkMenuView.Steam || !boardPort.TeamRoomOpen()) return;
                boardPort.ScanFoyerLanAddresses();
                string address = boardPort.SteamHasLobby ? boardPort.steamLobby.CurrentLobbyId
                    : boardPort.IsClient ? ClientHostAddress
                    : boardPort.foyerLanAddresses.Count > 0 ? boardPort.foyerLanAddresses[boardPort.foyerLanIndex] + ":" + boardPort.boundPort : "";
                if (address.Length > 0 && ClipboardBridge.SetText(address))
                {
                    copiedRoomId = boardPort.SteamHasLobby ? address : null;
                    copiedClientHostAddress = !boardPort.SteamHasLobby && boardPort.IsClient ? address : null;
                    copiedLanIndex = boardPort.foyerLanIndex;
                    boardPort.lobbyPanelState.lanCopyFeedbackUntil = 0f;
                    boardPort.steamBoardCopyFeedbackUntil = Time.unscaledTime + 2f;
                }
            }));
            boardPort.networkLanCopyButton = boardPort.CreateNetworkMenuButton("EtgmLanCopy", delegate
            {
                if (boardPort.networkMenuView != NetworkMenuView.Steam || !boardPort.TeamRoomOpen()) return;
                boardPort.ScanFoyerLanAddresses();
                string lanAddr = boardPort.foyerLanAddresses.Count > 0 ? boardPort.foyerLanAddresses[boardPort.foyerLanIndex] + ":" + boardPort.boundPort : "";
                if (lanAddr.Length > 0 && ClipboardBridge.SetText(lanAddr))
                {
                    boardPort.steamBoardCopyFeedbackUntil = 0f;
                    boardPort.lobbyPanelState.lanCopyFeedbackUntil = Time.unscaledTime + 2f;
                }
            });
            boardPort.networkLanCopyButton.IsVisible = false;
            boardPort.networkLanSwitchButton = boardPort.CreateNetworkMenuButton("EtgmLanSwitch", delegate
            {
                if (boardPort.networkMenuView != NetworkMenuView.Steam || !boardPort.TeamRoomOpen()) return;
                boardPort.ScanFoyerLanAddresses();
                if (boardPort.foyerLobbySelection.TryCycleLanAddress(boardPort.foyerLanAddresses.Count))
                    boardPort.lobbyPanelState.lanCopyFeedbackUntil = 0f;
            });
            boardPort.networkLanSwitchButton.IsVisible = false;
            EnsureMidRunJoinButton(boardPort);
            EnsureRuleCard(boardPort);
            boardPort.steamBoardCache.AllocateSlots();
            boardPort.lobbyPanelState.steamBoardCards = new LobbyFrame[SteamLobbySession.Capacity];
            boardPort.lobbyPanelState.steamBoardSlotStrip = new dfTextureSprite[SteamLobbySession.Capacity];
            boardPort.lobbyPanelState.steamBoardChipBg = new dfTextureSprite[SteamLobbySession.Capacity];
            boardPort.lobbyPanelState.steamBoardChipText = new dfLabel[SteamLobbySession.Capacity];
            for (int slot = 0; slot < SteamLobbySession.Capacity; slot++)
            {
                // 占用格的“盖字底”：旧素材格子里印着“等待玩家加入...”原字，有人进来时要先用底色盖掉再叠名字；
                // 现在整格是一张带框卡片（底色 SurfaceRaised + 1 像素描边 + 四角铆钉），底色仍是 steamBoardSlotBg。
                LobbyFrame card = LobbyBoardPort.LobbyMakeFrame(boardPort.networkMenu, "EtgmBoardCard" + slot, UiTheme.Border,
                    UiTheme.SurfaceRaised, true);
                LobbyBoardPort.LobbyShowFrame(card, false);
                boardPort.lobbyPanelState.steamBoardCards[slot] = card;
                boardPort.steamBoardCache.InstallBackground(slot, card.Fill);
                dfTextureSprite strip = LobbyBoardPort.LobbyImage(boardPort.networkMenu, "EtgmBoardSlotStrip" + slot,
                    Texture2D.whiteTexture, UiTheme.Border);
                strip.IsVisible = false;
                boardPort.lobbyPanelState.steamBoardSlotStrip[slot] = strip;
                dfTextureSprite chipBg = LobbyBoardPort.LobbyImage(boardPort.networkMenu, "EtgmBoardSlotChipBg" + slot,
                    Texture2D.whiteTexture, UiTheme.Sky);
                chipBg.IsVisible = false;
                boardPort.lobbyPanelState.steamBoardChipBg[slot] = chipBg;
                dfLabel chipText = boardPort.CreateNetworkMenuLabel("EtgmBoardSlotChip" + slot);
                chipText.WordWrap = false;
                chipText.TextAlignment = TextAlignment.Center;
                chipText.VerticalAlignment = dfVerticalAlignment.Middle;
                chipText.IsVisible = false;
                boardPort.lobbyPanelState.steamBoardChipText[slot] = chipText;
                dfTextureSprite icon = boardPort.networkMenu.AddControl<dfTextureSprite>();
                icon.name = "EtgmBoardSlotIcon" + slot;
                icon.IsInteractive = icon.CanFocus = false;
                icon.IsVisible = false;
                icon.Size = new Vector2(20f, 20f);
                boardPort.steamBoardCache.InstallIcon(slot, icon);
                dfLabel name = boardPort.CreateNetworkMenuLabel("EtgmBoardSlotName" + slot);
                name.WordWrap = false;
                name.TextAlignment = TextAlignment.Center;
                name.VerticalAlignment = dfVerticalAlignment.Middle;
                name.IsVisible = false;
                boardPort.steamBoardCache.InstallName(slot, name);
                dfLabel role = boardPort.CreateNetworkMenuLabel("EtgmBoardSlotRole" + slot);
                role.WordWrap = false;
                role.IsVisible = false;
                boardPort.steamBoardCache.InstallRole(slot, role);

                MemberActions actions = new MemberActions();
                memberActions[slot] = actions;
                actions.Kick = boardPort.CreateNetworkMenuButton("EtgmKick" + slot, delegate { pendingMemberKick = actions.Target; });
                actions.Confirm = boardPort.CreateNetworkMenuButton("EtgmConfirmKick" + slot, delegate
                {
                    KickTarget target = pendingMemberKick;
                    pendingMemberKick = default(KickTarget);
                    if (target.Matches(actions.Target)) boardPort.KickMember(target);
                });
                actions.Cancel = boardPort.CreateNetworkMenuButton("EtgmCancelKick" + slot, delegate { pendingMemberKick = default(KickTarget); });
                actions.Kick.IsVisible = actions.Confirm.IsVisible = actions.Cancel.IsVisible = false;
            }
        }

        internal void EnsureMidRunJoinButton(LobbyBoardPort boardPort)
        {
            if (boardPort.networkMidRunJoinButton != null || boardPort.networkMenu == null) return;
            boardPort.networkMidRunJoinButton = boardPort.CreateNetworkMenuButton("EtgmMidRunJoin", delegate
            {
                bool onBoard = boardPort.networkMenuView == NetworkMenuView.Steam && boardPort.TeamRoomOpen();
                bool onSetup = boardPort.networkMenuView == NetworkMenuView.SteamCreate
                    || boardPort.networkMenuView == NetworkMenuView.Choose;
                if (!onBoard && !onSetup) return;
                boardPort.ToggleAllowMidRunJoin();
            });
            boardPort.networkMidRunJoinButton.IsVisible = false;
            if (boardPort.networkFriendlyGoopButton == null)
            {
                boardPort.networkFriendlyGoopButton = boardPort.CreateNetworkMenuButton("EtgmFriendlyGoop", delegate
                {
                    if (boardPort.networkMenuView != NetworkMenuView.Steam || !boardPort.TeamRoomOpen()) return;
                    boardPort.ToggleFriendlyGoopDamageRule();
                });
                boardPort.networkFriendlyGoopButton.IsVisible = false;
            }
        }

        internal void HideSteamBoardControls(LobbyBoardPort boardPort)
        {
            boardPort.steamBoardCopyFeedbackUntil = 0f;
            boardPort.lobbyPanelState.lanCopyFeedbackUntil = 0f;
            if (boardPort.lobbyPanelState.ruleDialog != null)
            {
                CloseRuleDialog(boardPort, false);
                ShowRuleCard(boardPort, false);
            }
            boardPort.steamBoardCache.HideNotice();
            if (boardPort.networkMidRunJoinButton != null && boardPort.networkMenuView != NetworkMenuView.SteamCreate
                && boardPort.networkMenuView != NetworkMenuView.Choose)
                boardPort.networkMidRunJoinButton.IsVisible = false;
            if (boardPort.networkFriendlyGoopButton != null) boardPort.networkFriendlyGoopButton.IsVisible = false;
            if (boardPort.networkLanCopyButton != null) boardPort.networkLanCopyButton.IsVisible = false;
            if (boardPort.networkLanSwitchButton != null) boardPort.networkLanSwitchButton.IsVisible = false;
            boardPort.lobbyPanelState.steamBoardUsingFallback = false;
            boardPort.steamBoardCache.HideBackgrounds();
            if (boardPort.lobbyPanelState.steamBoardCards != null)
                foreach (LobbyFrame card in boardPort.lobbyPanelState.steamBoardCards) LobbyBoardPort.LobbyShowFrame(card, false);
            if (boardPort.lobbyPanelState.steamBoardSlotStrip != null)
                foreach (dfTextureSprite strip in boardPort.lobbyPanelState.steamBoardSlotStrip)
                    if (strip != null) strip.IsVisible = false;
            if (boardPort.lobbyPanelState.steamBoardChipBg != null)
                foreach (dfTextureSprite chip in boardPort.lobbyPanelState.steamBoardChipBg)
                    if (chip != null) chip.IsVisible = false;
            if (boardPort.lobbyPanelState.steamBoardChipText != null)
                foreach (dfLabel chip in boardPort.lobbyPanelState.steamBoardChipText)
                    if (chip != null) chip.IsVisible = false;
            pendingMemberKick = default(KickTarget);
            foreach (MemberActions actions in memberActions)
                if (actions != null) actions.Kick.IsVisible = actions.Confirm.IsVisible = actions.Cancel.IsVisible = false;
            boardPort.steamBoardCache.HideSlotLabelsAndIcons();
            if (boardPort.networkSteamMembers != null) boardPort.networkSteamMembers.IsVisible = false;
        }

        // 房间开着时的每帧刷新：名单（成员进出是异步的）、复制反馈、开始按钮状态、假人。
        internal void TickSteamBoardPage(LobbyBoardPort boardPort)
        {
            if (boardPort.networkMenuView != NetworkMenuView.Steam) return;
            if (!boardPort.TeamRoomOpen()) return;
            EnsureSteamBoardControls(boardPort);
            TickRuleCard(boardPort);
            boardPort.ScanFoyerLanAddresses();
            bool dualStackHost = !boardPort.IsClient && boardPort.SteamHasLobby && boardPort.UsesUdpTransport;
            bool hasLanAddress = boardPort.foyerLanAddresses.Count > 0;
            if (boardPort.networkSteamCopyButton != null)
                boardPort.networkSteamCopyButton.IsEnabled = boardPort.SteamHasLobby || boardPort.IsClient || hasLanAddress;
            if (boardPort.networkLanCopyButton != null)
            {
                boardPort.networkLanCopyButton.IsVisible = dualStackHost;
                boardPort.networkLanCopyButton.IsEnabled = dualStackHost && hasLanAddress;
                boardPort.networkLanCopyButton.Text = Time.unscaledTime < boardPort.lobbyPanelState.lanCopyFeedbackUntil
                    ? LobbyBoardPort.MenuText("LAN COPIED", "已复制 IP") : LobbyBoardPort.MenuText("COPY LAN IP", "复制局域网地址");
            }
            if (boardPort.networkLanSwitchButton != null)
            {
                bool showSwitch = dualStackHost && boardPort.foyerLanAddresses.Count > 1;
                boardPort.networkLanSwitchButton.IsVisible = showSwitch;
                boardPort.networkLanSwitchButton.IsEnabled = showSwitch;
                boardPort.networkLanSwitchButton.Text = LobbyBoardPort.MenuText("NIC (", "网卡 (")
                    + (boardPort.foyerLanIndex + 1) + "/" + Mathf.Max(1, boardPort.foyerLanAddresses.Count) + ")";
            }
            boardPort.steamBoardCache.Notice.Text = boardPort.TeamRoomNoticeText();
            boardPort.steamBoardCache.Notice.IsVisible = boardPort.steamBoardCache.Notice.Text.Length > 0;
            // 单设备预览：只有配置文件显式打开 Debug.SteamBoardFakeJoin 才响应（默认关）。
            if (boardPort.cfgDebugFakeJoin != null && boardPort.cfgDebugFakeJoin.Value)
            {
                if (Input.GetKeyDown(KeyCode.F7))
                    boardPort.steamBoardFakeCount = Mathf.Min(LobbyBoardPort.MaxPeers, boardPort.steamBoardFakeCount + 1);
                if (Input.GetKeyDown(KeyCode.F8))
                    boardPort.steamBoardFakeCount = Mathf.Max(0, boardPort.steamBoardFakeCount - 1);
            }
            else
            {
                boardPort.steamBoardFakeCount = 0;
            }
            if (boardPort.networkSteamStartButton != null)
            {
                bool host = boardPort.hosting && !boardPort.IsClient;
                boardPort.networkSteamStartButton.Text = host
                    ? LobbyBoardPort.MenuText("SELECT CHARACTER", "进入选角")
                    : LobbyBoardPort.MenuText("WAITING FOR HOST", "等待房主进入选角");
                boardPort.networkSteamStartButton.IsEnabled = host && !boardPort.teamEntryCommitted && boardPort.LobbyAdmissionsClear();
            }
            boardPort.networkSteamHostButton.Text = boardPort.SteamHasLobby
                ? LobbyBoardPort.MenuText("INVITE", "邀请好友") : LobbyBoardPort.MenuText("SWITCH LAN IP", "切换局域网地址");
            boardPort.networkSteamHostButton.IsEnabled = boardPort.SteamHasLobby || boardPort.foyerLanAddresses.Count > 1;
            boardPort.networkSteamHostButton.IsVisible = boardPort.SteamHasLobby || !boardPort.IsClient;
            boardPort.networkSteamJoinButton.Text = Time.unscaledTime <= boardPort.teamLeaveConfirmUntil
                ? LobbyBoardPort.MenuText("CONFIRM LEAVE", "确认退出")
                : boardPort.hosting && !boardPort.IsClient ? LobbyBoardPort.MenuText("DISBAND TEAM", "解散队伍") : LobbyBoardPort.MenuText("LEAVE TEAM", "离开队伍");
        }

        internal void LayoutSteamBoard(LobbyBoardPort boardPort, LobbyLayout page, float w, Vector2 screen, float s)
        {
            // w 是扣除右上时钟与角标后的顶栏右界。
            LobbyBoardPort.LobbyPlace(boardPort.networkSteamJoinButton, w - 366, LobbyMetrics.LobbyTopActionY(LobbyMetrics.LobbyScreenScale(s, screen.y, Screen.height)),
                220, 44, s);
            boardPort.LobbyActionStyle(boardPort.networkSteamJoinButton, LobbyButtonKind.Danger, "icon_exit");
            float x = LobbyMetrics.LobbyMargin + LobbyMetrics.LobbyGap, width = page.LeftWidth - 2 * LobbyMetrics.LobbyGap;
            float half = (width - LobbyMetrics.LobbyGap) / 2;
            LobbyBoardPort.LobbyPlace(boardPort.menuVisibilityTitle, x, 166, boardPort.SteamHasLobby ? 180 : width, 28, s);
            LobbyBoardPort.LobbyHeading(boardPort.menuVisibilityTitle, 18);
            boardPort.menuVisibilityTitle.Text = boardPort.SteamHasLobby ? LobbyBoardPort.MenuText("Visibility", "房间可见性")
                : LobbyBoardPort.MenuText("LAN  /  Join by IP", "局域网  /  使用 IP 加入");
            boardPort.networkSteamPublicButton.IsVisible = boardPort.networkSteamFriendsButton.IsVisible = boardPort.SteamHasLobby;
            if (boardPort.SteamHasLobby)
            {
                float segment = (width - 192 - 8) / 2;
                LobbyBoardPort.LobbyPlace(boardPort.networkSteamPublicButton, x + 192, 158, segment, LobbyMetrics.LobbyRow, s);
                LobbyBoardPort.LobbyPlace(boardPort.networkSteamFriendsButton, x + 200 + segment, 158, segment, LobbyMetrics.LobbyRow, s);
                boardPort.SetVisibilitySegments(boardPort.SteamVisibilityChangeAvailable());
            }
            boardPort.networkFriendlyGoopButton.IsVisible = true;
            LobbyBoardPort.LobbyPlace(boardPort.networkFriendlyGoopButton, x, 214, half, LobbyMetrics.LobbyRow, s);
            var difficulty = boardPort.Difficulty;
            boardPort.SetLobbyCheck(boardPort.networkFriendlyGoopButton, !difficulty.Ready ? LobbyCheckState.Pending
                : FoyerLobbyRules.FriendlyGoopDamageAllowed(boardPort.lobbyRules) ? LobbyCheckState.Checked : LobbyCheckState.Unchecked,
                LobbyBoardPort.MenuText("Friendly goop damage", "友方火毒伤害"), difficulty.Editable);
            boardPort.networkMidRunJoinButton.IsVisible = !boardPort.IsClient && (boardPort.hosting || boardPort.SteamIsHostSide());
            if (boardPort.networkMidRunJoinButton.IsVisible)
            {
                LobbyBoardPort.LobbyPlace(boardPort.networkMidRunJoinButton, x + half + LobbyMetrics.LobbyGap, 214, half, LobbyMetrics.LobbyRow, s);
                boardPort.SetLobbyCheck(boardPort.networkMidRunJoinButton, boardPort.allowMidRunJoin ? LobbyCheckState.Checked : LobbyCheckState.Unchecked,
                    LobbyBoardPort.MenuText("Mid-run join", "允许中途加入"), !boardPort.teamEntryCommitted);
            }
            LobbyBoardPort.LobbyPlaceRaw(boardPort.menuDivider, x * s, 267 * s, width * s, LobbyBoardPort.LobbyLine(s));
            LayoutRuleCard(boardPort, page.Width, page.Height, s);
            LobbyBoardEntry[] entries = boardPort.TeamRoomEntries();
            string clientHost = boardPort.IsClient && !boardPort.SteamHasLobby ? ClientHostAddress : null;
            if (Time.unscaledTime < boardPort.steamBoardCopyFeedbackUntil)
            {
                bool sameTarget;
                if (boardPort.SteamHasLobby) sameTarget = copiedRoomId == boardPort.steamLobby.CurrentLobbyId;
                else if (boardPort.IsClient) sameTarget = copiedClientHostAddress == clientHost;
                else sameTarget = copiedRoomId == null && copiedClientHostAddress == null && copiedLanIndex == boardPort.foyerLanIndex;
                if (!sameTarget) boardPort.steamBoardCopyFeedbackUntil = 0f;
            }
            if (boardPort.networkSteamCopyButton != null)
            {
                boardPort.networkSteamCopyButton.Text = Time.unscaledTime < boardPort.steamBoardCopyFeedbackUntil
                    ? LobbyBoardPort.MenuText("COPIED", "已复制")
                    : boardPort.SteamHasLobby ? LobbyBoardPort.MenuText("COPY ROOM ID", "复制房间号") : LobbyBoardPort.MenuText("COPY ADDRESS", "复制连接地址");
            }
            if (boardPort.networkSteamStatus != null) boardPort.networkSteamStatus.Text = BoardSubtitle(boardPort, entries, clientHost);
            LobbyBoardPort.LobbyPlace(boardPort.networkSteamStatus, x, 510, width, 44, s);
            LobbyBoardPort.LobbyLabelStyle(boardPort.networkSteamStatus, 16);
            boardPort.networkSteamStatus.WordWrap = true;
            LobbyBoardPort.LobbyPlace(boardPort.steamBoardCache.Notice, x, 558, width, page.Bottom - LobbyMetrics.LobbyGap - 558, s);
            LobbyBoardPort.LobbyLabelStyle(boardPort.steamBoardCache.Notice, 16);
            boardPort.steamBoardCache.Notice.WordWrap = true;
            boardPort.steamBoardCache.Notice.Color = LobbyBoardPort.LobbyCoral;

            float rightX = page.RightX + LobbyMetrics.LobbyGap, rightWidth = page.RightWidth - 2 * LobbyMetrics.LobbyGap;
            LobbyBoardPort.LobbyPlaceFrame(boardPort.menuDetailFrame, page.RightX, LobbyMetrics.LobbyHeader + LobbyMetrics.LobbyGap, page.RightWidth,
                page.Bottom - LobbyMetrics.LobbyHeader - LobbyMetrics.LobbyGap, s);
            string hoveredName = UpdateSteamBoardSlots(boardPort, page, s, entries);
            dfLabel caption = boardPort.menuGateCaption;
            LobbyBoardPort.LobbyPlace(caption, rightX, 118, rightWidth, 32, s);
            caption.Text = hoveredName ?? LobbyBoardPort.MenuText("SQUAD", "小队席位");
            LobbyBoardPort.LobbyHeading(caption, 22);
            if (hoveredName != null && caption.Font != null && caption.Font.IsValid)
            {
                float widthNeeded = caption.GetAutosizeWidth();
                if (widthNeeded > caption.Width) caption.TextScale *= caption.Width / widthNeeded;
            }
            float toolsY = page.Bottom - LobbyMetrics.LobbyGap - LobbyMetrics.LobbyRow;
            float inviteWidth = boardPort.networkLanSwitchButton.IsVisible ? (rightWidth - LobbyMetrics.LobbyGap) / 2 : rightWidth;
            LobbyBoardPort.LobbyPlace(boardPort.networkSteamHostButton, rightX, toolsY, inviteWidth, LobbyMetrics.LobbyRow, s);
            boardPort.LobbyActionStyle(boardPort.networkSteamHostButton, LobbyButtonKind.Secondary,
                boardPort.SteamHasLobby ? "icon_invite" : "icon_ip");
            if (boardPort.networkLanSwitchButton.IsVisible)
            {
                LobbyBoardPort.LobbyPlace(boardPort.networkLanSwitchButton, rightX + inviteWidth + LobbyMetrics.LobbyGap, toolsY, inviteWidth, LobbyMetrics.LobbyRow, s);
                boardPort.LobbyActionStyle(boardPort.networkLanSwitchButton, LobbyButtonKind.Secondary, "icon_ip");
            }
            LobbyBoardPort.LobbyPlace(boardPort.networkSteamCopyButton, LobbyMetrics.LobbyMargin, page.FooterY,
                LobbyMetrics.LobbyCopyWidth, LobbyMetrics.LobbyAction, s);
            boardPort.LobbyActionStyle(boardPort.networkSteamCopyButton, LobbyButtonKind.Secondary, "icon_copy");
            if (boardPort.networkLanCopyButton.IsVisible)
            {
                LobbyBoardPort.LobbyPlace(boardPort.networkLanCopyButton, LobbyMetrics.LobbyLanCopyX, page.FooterY,
                    LobbyMetrics.LobbyLanCopyWidth, LobbyMetrics.LobbyAction, s);
                boardPort.LobbyActionStyle(boardPort.networkLanCopyButton, LobbyButtonKind.Secondary, "icon_ip");
            }
        }

        // 右卡四席按卡片宽度伸缩，最下方为邀请 / 网卡操作保留一行。
        private string UpdateSteamBoardSlots(LobbyBoardPort boardPort, LobbyLayout page, float s, LobbyBoardEntry[] entries)
        {
            if (boardPort.networkMenu == null || !boardPort.steamBoardCache.HasSlots) return null;
            string hoveredName = null, confirmation = null;
            boardPort.lobbyPanelState.steamBoardUsingFallback = false;
            if (boardPort.networkSteamMembers != null) boardPort.networkSteamMembers.IsVisible = false;
            float cellW = (page.RightWidth - 2 * LobbyMetrics.LobbyGap) * s;
            for (int slot = 0; slot < boardPort.steamBoardCache.SlotCount; slot++)
            {
                LobbyBoardEntry entry = entries != null && slot < entries.Length
                    ? entries[slot] : default(LobbyBoardEntry);
                dfTextureSprite icon = boardPort.steamBoardCache.IconAt(slot);
                dfLabel name = boardPort.steamBoardCache.NameAt(slot);
                dfLabel role = boardPort.steamBoardCache.RoleAt(slot);
                float x = (page.RightX + LobbyMetrics.LobbyGap) * s;
                float y = (160f + slot * 98f) * s;
                // 卡片 = SurfaceRaised 底 + 1 像素 Border 描边；本机玩家的卡描边换成黄铜，空位用更暗的 Surface。
                LobbyFrame card = boardPort.lobbyPanelState.steamBoardCards != null && slot < boardPort.lobbyPanelState.steamBoardCards.Length ? boardPort.lobbyPanelState.steamBoardCards[slot] : default(LobbyFrame);
                if (card.HasValue)
                {
                    LobbyBoardPort.LobbyShowFrame(card, true);
                    LobbyBoardPort.LobbyPlaceFrame(card, x / s, y / s, cellW / s, 88f, s);
                    LobbyBoardPort.LobbyFrameColors(card, entry.Present && entry.Self ? UiTheme.Brass : UiTheme.Border,
                        entry.Present ? UiTheme.SurfaceRaised : UiTheme.Surface);
                }
                // 顶上一条槽位色（空位是暗线；重连保留的席位压暗，与结算页的离线卡同做法）。
                dfTextureSprite strip = boardPort.lobbyPanelState.steamBoardSlotStrip != null ? boardPort.lobbyPanelState.steamBoardSlotStrip[slot] : null;
                if (strip != null)
                {
                    float unit = LobbyBoardPort.LobbyLine(s);
                    strip.IsVisible = true;
                    strip.RelativePosition = new Vector3(x + 4f * unit, y + 4f * unit, 0f);
                    strip.Size = new Vector2(cellW - 8f * unit, 4f * unit);
                    strip.Color = entry.Present ? UiTheme.WithAlpha(LobbyBoardPort.SlotColor(slot), entry.Reconnecting ? 0.4f : 1f)
                        : (Color)UiTheme.Line;
                }
                // 「重连中」天蓝小标签（右上角）；出现时名字标签让出它的位置。
                bool chip = entry.Present && entry.Reconnecting;
                dfTextureSprite chipBg = boardPort.lobbyPanelState.steamBoardChipBg != null ? boardPort.lobbyPanelState.steamBoardChipBg[slot] : null;
                dfLabel chipText = boardPort.lobbyPanelState.steamBoardChipText != null ? boardPort.lobbyPanelState.steamBoardChipText[slot] : null;
                if (chipBg != null && chipText != null)
                {
                    chipBg.IsVisible = chipText.IsVisible = chip;
                    if (chip)
                    {
                        chipBg.RelativePosition = new Vector3(x + cellW - 72f * s, y + 14f * s, 0f);
                        chipBg.Size = new Vector2(64f * s, 22f * s);
                        chipText.RelativePosition = chipBg.RelativePosition;
                        chipText.Size = chipBg.Size;
                        LobbyBoardPort.LobbyLabelStyle(chipText, 14);
                        chipText.Color = UiTheme.Backdrop;
                        chipText.Text = LobbyBoardPort.MenuText("REJOIN", "重连中");
                    }
                }
                MemberActions actions = memberActions[slot];
                actions.Target = entry.Present && !entry.Host && !entry.Self && !entry.Reconnecting && !boardPort.teamEntryCommitted
                    ? boardPort.KickCandidate(entry) : default(KickTarget);
                bool confirming = actions.Target.Matches(pendingMemberKick);
                actions.Kick.IsVisible = actions.Target.Slot != 0 && !confirming;
                actions.Confirm.IsVisible = actions.Cancel.IsVisible = confirming;
                if (actions.Kick.IsVisible)
                {
                    actions.Kick.Text = LobbyBoardPort.MenuText("Kick", "踢出");
                    LobbyBoardPort.LobbyPlace(actions.Kick, (x + cellW) / s - 94, y / s + 43, 82, 34, s);
                    boardPort.LobbyActionStyle(actions.Kick, LobbyButtonKind.Danger);
                }
                if (confirming)
                {
                    confirmation = LobbyBoardPort.MenuText("Kick ", "踢出 ") + entry.Name + "?";
                    actions.Confirm.Text = LobbyBoardPort.MenuText("Confirm", "确认踢出");
                    actions.Cancel.Text = LobbyBoardPort.MenuText("Cancel", "取消");
                    float half = (cellW / s - 32) / 2;
                    LobbyBoardPort.LobbyPlace(actions.Confirm, x / s + 12, y / s + 43, half, 34, s);
                    LobbyBoardPort.LobbyPlace(actions.Cancel, x / s + half + 20, y / s + 43, half, 34, s);
                    boardPort.LobbyActionStyle(actions.Confirm, LobbyButtonKind.Danger);
                    boardPort.LobbyActionStyle(actions.Cancel, LobbyButtonKind.Secondary);
                }
                if (name != null)
                {
                    name.IsVisible = true;
                    name.RelativePosition = new Vector3(x + 42f * s, y + 12f * s, 0f);
                    name.Size = new Vector2(cellW - (chip ? 126f : 54f) * s, 32f * s);
                    name.TextAlignment = TextAlignment.Left;
                    LobbyBoardPort.LobbyLabelStyle(name, 18);
                    string label = entry.Present
                        ? entry.Name
                        : LobbyBoardPort.MenuText("WAITING FOR PLAYER", "等待玩家加入");
                    string displayName = LobbyBoardPort.FitLobbyLabel(name, label);
                    // 纯表情昵称可能在标签清洗后变空，用看板席位号区分玩家。
                    if (entry.Present && displayName.Length == 0)
                        displayName = LobbyBoardPort.FitLobbyLabel(name, LobbyBoardPort.MenuText("SLOT ", "座位 ") + (slot + 1));
                    name.Text = displayName;
                    // 非交互标签不参与 dfGUI 命中。只在当前大厅检查被省略的昵称，屏幕矩形以左上为原点。
                    if (!confirming && entry.Present && displayName != name.Tooltip && name.IsVisible && dfGUIManager.GetModalControl() == boardPort.networkMenu)
                    {
                        Vector3 mouse = Input.mousePosition;
                        if (name.GetScreenRect().Contains(new Vector2(mouse.x, Screen.height - mouse.y)))
                            hoveredName = name.Tooltip;
                    }
                    name.Color = !entry.Present || entry.Reconnecting ? LobbyBoardPort.LobbyMuted
                        : entry.Self ? LobbyBoardPort.LobbyGreen : LobbyBoardPort.LobbyInk;
                }
                role.IsVisible = !confirming;
                role.RelativePosition = new Vector3(x + 42f * s, y + 48f * s, 0f);
                role.Size = new Vector2(cellW - (actions.Kick.IsVisible ? 140f : 54f) * s, 24f * s);
                LobbyBoardPort.LobbyLabelStyle(role, 14);
                role.Color = LobbyBoardPort.LobbyMuted;
                string originTag = !entry.Present || entry.Host ? ""
                    : entry.Origin == PeerTransportOrigin.Lan ? LobbyBoardPort.MenuText(" · LAN", " · 局域网")
                    : entry.Origin == PeerTransportOrigin.Steam ? " · Steam" : "";
                role.Text = !entry.Present ? LobbyBoardPort.MenuText("OPEN SEAT", "开放席位") : (entry.Host ? LobbyBoardPort.MenuText("HOST", "房主") : LobbyBoardPort.MenuText("PLAYER", "队员"))
                    + (entry.Self ? LobbyBoardPort.MenuText(" · YOU", " · 你") : "") + originTag
                    + (entry.Reconnecting ? LobbyBoardPort.MenuText(" · RECONNECTING", " · 重连中") : "");
                if (icon != null)
                {
                    icon.IsVisible = true;
                    icon.RelativePosition = new Vector3(x + 8f * s, y + 20f * s, 0f);
                    icon.Size = new Vector2(20f * s, 20f * s);
                    string iconKey = !entry.Present ? "icon_wait"
                        : entry.Host ? "icon_host"
                        : entry.Origin == PeerTransportOrigin.Lan ? "icon_ip"
                        : entry.Origin == PeerTransportOrigin.Steam ? "icon_steam"
                        : boardPort.SteamHasLobby ? "icon_steam" : "icon_ip";
                    Texture2D sprite = boardPort.LobbySprite(iconKey, false);
                    icon.Texture = sprite != null ? sprite : Texture2D.whiteTexture;
                    icon.Color = sprite != null ? Color.white : (Color)UiTheme.Brass;
                }
            }
            if (confirmation == null) pendingMemberKick = default(KickTarget);
            return confirmation ?? hoveredName;
        }

        internal string SteamBoardFallbackText(LobbyBoardPort boardPort, LobbyBoardEntry[] entries)
        {
            StringBuilder sb = new StringBuilder();
            for (int slot = 0; slot <= LobbyBoardPort.MaxPeers; slot++)
            {
                LobbyBoardEntry entry = entries != null && slot < entries.Length
                    ? entries[slot] : default(LobbyBoardEntry);
                if (slot > 0) sb.Append('\n');
                sb.Append(LobbyBoardPort.MenuText("SLOT ", "座位 ")).Append(slot + 1).Append("  ");
                if (!entry.Present)
                {
                    sb.Append(LobbyBoardPort.MenuText("WAITING FOR PLAYERS...", "等待玩家加入…"));
                    continue;
                }
                sb.Append(entry.Name);
                if (entry.Host) sb.Append(LobbyBoardPort.MenuText(" [host]", "（房主）"));
                if (entry.Self) sb.Append(LobbyBoardPort.MenuText("", "（你）"));
                if (entry.Reconnecting) sb.Append(LobbyBoardPort.MenuText(" (reconnecting)", "（重连中）"));
            }
            return sb.ToString();
        }

        // 状态行：显示双通道连接信息、人数与中途加入状态。
        private static string BoardSubtitle(LobbyBoardPort boardPort, LobbyBoardEntry[] entries, string clientHost)
        {
            int present = 0;
            if (entries != null)
                for (int i = 0; i < entries.Length; i++)
                    if (entries[i].Present) present++;
            string lanText = (boardPort.foyerLanAddresses.Count > 0 ? boardPort.foyerLanAddresses[boardPort.foyerLanIndex] : "--") + ":" + boardPort.boundPort;
            string head;
            if (boardPort.SteamHasLobby && !boardPort.IsClient && boardPort.UsesUdpTransport)
                head = LobbyBoardPort.MenuText("Steam+LAN · Room ", "Steam+局域网 · 房间 ") + boardPort.steamLobby.CurrentLobbyId + " · " + lanText;
            else if (boardPort.SteamHasLobby)
                head = LobbyBoardPort.MenuText("ROOM ", "房间 ") + boardPort.steamLobby.CurrentLobbyId;
            else if (boardPort.IsClient)
                head = LobbyBoardPort.MenuText("HOST ", "主机 ") + clientHost;
            else
                head = LobbyBoardPort.MenuText("LAN ", "局域网 ") + lanText;
            string midTag = !boardPort.IsClient ? (boardPort.allowMidRunJoin
                ? LobbyBoardPort.MenuText(" · Mid-Run:ON", " · 中途加入:开")
                : LobbyBoardPort.MenuText(" · Mid-Run:OFF", " · 中途加入:关")) : "";
            return head + "  " + present + "/" + (LobbyBoardPort.MaxPeers + 1) + midTag;
        }

        internal void OpenRuleDialog(LobbyBoardPort boardPort)
        {
            boardPort.lobbyPanelState.ruleDraft = boardPort.Difficulty.Rules;
            boardPort.lobbyPanelState.ruleTemplate = boardPort.lobbyPanelState.ruleDraft.ClassifyPreset();
            if (boardPort.lobbyPanelState.ruleTemplate == DifficultyPresetId.Custom) boardPort.lobbyPanelState.ruleTemplate = DifficultyPresetId.Normal;
            boardPort.lobbyPanelState.rulePage = 0;
            boardPort.lobbyPanelState.ruleDialog.IsVisible = true;
            boardPort.lobbyPanelState.ruleDialog.BringToFront();
            dfGUIManager.PushModal(boardPort.lobbyPanelState.ruleDialog);
            boardPort.LayoutMenuPresentation();
            boardPort.lobbyPanelState.ruleTabs[0].Focus();
        }

        internal void ApplyRuleDraft(LobbyBoardPort boardPort)
        {
            if (boardPort.ApplyRuleDraft(boardPort.lobbyPanelState.ruleDraft)) CloseRuleDialog(boardPort, true);
        }

        internal void RefreshGuestDraft(LobbyBoardPort boardPort, LobbyBoardPort.DifficultyView difficulty)
        {
            if (!difficulty.Editable) boardPort.lobbyPanelState.ruleDraft = difficulty.Rules;
        }
    }
}
