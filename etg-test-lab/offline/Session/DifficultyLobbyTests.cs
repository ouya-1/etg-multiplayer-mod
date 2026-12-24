using System;

namespace EtgMultiplayer
{
    // #2367 M1: compile with the real, Unity-free rules and codec.
    partial class EtgMultiplayerPlugin
    {
        enum NetworkMenuView { Steam }
        NetworkMenuView networkMenuView = NetworkMenuView.Steam;
        bool hosting = true, IsClient, SteamHasLobby = true;
        bool teamEntryCommitted = false, lobbyReturning = false, hostContinuationPending = false;
        object continuingHostCheckpoint = null;
        int lobbyEpoch = 1, lobbyStage, lobbyConfigRevision;
        readonly LobbyReadinessCore lobbyReadiness = new LobbyReadinessCore();
        RunDifficultyRules lobbyDifficulty { get { return lobbyReadiness.Difficulty; } }
        bool lobbyDifficultyKnown { get { return lobbyReadiness.DifficultyKnown; } }
        bool TeamRoomOpen() { return true; }
        string trace = "";
        void ResetLobbyReadiness() { trace += "reset "; lobbyReadiness.InvalidateReadiness(); }
        RunDifficultyRules sentRules;
        int sentReady, sentRevision;
        void SendLobbyState()
        {
            sentRules = lobbyDifficulty;
            sentReady = lobbyReadiness.Ready;
            sentRevision = lobbyConfigRevision;
            trace += "send ";
        }
        void TickSteamRoomPublication() { trace += "publish "; }
        void SaveLocalHostDifficultyPreference(RunDifficultyRules rules)
        {
            if (!rules.Equals(lobbyDifficulty)) throw new Exception("stale preference");
            trace += "save ";
        }

        internal delegate void MouseEventHandler();
        internal class dfButton
        {
            internal MouseEventHandler Click;
            internal Action Focus;
        }
        class dfControl { internal bool IsEnabled, IsVisible = true; }
        class dfSlider : dfControl
        {
            internal float StepSize, ScrollSize;
            internal event Action<dfControl, float> ValueChanged;
            float maximum = 100, current = 10;
            internal float MaxValue
            {
                get { return maximum; }
                set { maximum = value; if (current > maximum) Value = maximum; }
            }
            internal float Value
            {
                get { return current; }
                set
                {
                    if (current == value) return;
                    current = value;
                    ValueChanged(this, value);
                }
            }
        }
        static class Mathf
        {
            internal static int Clamp(int value, int min, int max) { return Math.Min(max, Math.Max(min, value)); }
        }
        static string MenuText(string english, string chinese) { return chinese; }
        internal class Dialog
        {
            internal bool IsVisible;
            internal void BringToFront() { }
        }
        internal class LobbyPanelState
        {
            internal RunDifficultyRules ruleDraft;
            internal DifficultyPresetId ruleTemplate;
            internal int rulePage;
            internal RuleStep[][] rulePages;
            internal readonly Dialog ruleDialog = new Dialog();
            internal dfButton ruleCustom, ruleApply, ruleCancel;
            internal readonly dfButton[] ruleTabs = { new dfButton() };
        }
        class ModalStack
        {
            internal Dialog current;
            internal Action<string> Record;
            internal void PushModal(Dialog dialog) { current = dialog; Record("push "); }
            internal Dialog GetModalControl() { return current; }
            internal void PopModal() { current = null; Record("pop "); }
        }
        readonly ModalStack dfGUIManager = new ModalStack();
        readonly LobbyPanelState lobbyPanelState = new LobbyPanelState();
        dfButton CreateNetworkMenuButton(string name, MouseEventHandler click) { return new dfButton { Click = click }; }
        dfButton RuleDialogButton(LobbyBoardPort port, string name, MouseEventHandler click) { return new dfButton { Click = click }; }
        void LayoutMenuPresentation() { trace += "layout "; }

        internal void ExerciseSliders(Action<bool,string> check)
        {
            var port = new LobbyBoardPort(this);
            var panel = lobbyPanelState;
            RegisterRuleButtons(port);
            var normal = RunDifficultyRules.CreateNormal();
            lobbyReadiness.AcceptDifficulty(normal);
            var control = new dfSlider();
            var slider = new RuleSlider(control);
            check(control.StepSize == 1 && control.ScrollSize == 1, "drag and keyboard use single ticks");
            for (int page = 0; page < panel.rulePages.Length; page++)
            {
                panel.rulePage = page;
                for (int row = 0; row < panel.rulePages[page].Length; row++)
                {
                    RuleStep item = panel.rulePages[page][row];
                    panel.ruleDraft = normal;
                    int initial = item.Value();
                    slider.Bind(item, initial, port.Difficulty.Editable);
                    check(control.IsEnabled && control.Value * item.Step + item.Min == initial && panel.ruleDraft.Equals(normal),
                        item.English + " page refresh does not write back");
                    control.Value = control.MaxValue;
                    check(item.Value() == item.Max, item.English + " right endpoint");
                    StepRule(port, row, -1);
                    slider.Bind(item, item.Value(), true);
                    check(control.Value == control.MaxValue - 1 && item.Value() == item.Max - item.Step, item.English + " left button");
                    control.Value = 0;
                    check(item.Value() == item.Min, item.English + " left endpoint");
                    StepRule(port, row, 1);
                    check(item.Value() == item.Min + item.Step, item.English + " right button");
                }
            }
            panel.ruleDraft = normal;
            RuleStep armor = panel.rulePages[3][5];
            slider.Bind(armor, armor.Value(), true);
            control.Value = 3;
            check(panel.ruleDraft.BossReviveHalfHearts == 1 && panel.ruleDraft.BossReviveArmor == 3, "drag away from paired vanilla");
            control.Value = 0;
            check(armor.Format(armor.Value()) == "原样" && panel.ruleDraft.Equals(normal), "drag back restores both sentinels");
            control.IsVisible = false;
            control.Value = 4;
            check(panel.ruleDraft.Equals(normal), "hidden row ignores the previous page's mouse target");
            control.IsVisible = true;
            RuleStep jam = panel.rulePages[2][0];
            slider.Bind(jam, jam.Value(), true);
            control.Value = 73;
            check(panel.ruleDraft.MobJamPp == 73 && lobbyDifficulty.Equals(normal) && trace == "", "drag edits only the draft");
            panel.ruleDraft = normal.WithLobbyPreset(DifficultyPresetId.Hard);
            RuleStep health = panel.rulePages[0][1];
            slider.Bind(health, health.Value(), true);
            check(panel.ruleDraft.Equals(RunDifficultyRules.CreateHard()) && control.Value == 13 && health.Format(health.Value()) == "115%",
                "shrinking the range on preset refresh cannot overwrite either field");
            IsClient = true;
            RefreshGuestDraft(port, port.Difficulty);
            slider.Bind(health, health.Value(), port.Difficulty.Editable);
            check(!control.IsEnabled && control.Value == 10, "guest follows the host");
            control.Value = 20;
            check(panel.ruleDraft.Equals(normal) && trace == "", "read-only slider ignores change notifications");
        }

        internal void ExerciseDialog(Action<bool,string> check)
        {
            var port = new LobbyBoardPort(this);
            var panel = lobbyPanelState;
            RegisterRuleButtons(port);
            dfGUIManager.Record = step => trace += step;
            panel.ruleTabs[0].Focus = delegate { trace += "tab "; };
            panel.ruleCustom.Focus = delegate {
                check(dfGUIManager.current == null && !panel.ruleDialog.IsVisible && panel.ruleDraft.Equals(default(RunDifficultyRules)),
                    "return focus only after dismiss and clear");
                trace += "focus ";
            };
            RunDifficultyRules normal = RunDifficultyRules.CreateNormal();
            RunDifficultyRules hard = RunDifficultyRules.CreateHard();
            lobbyReadiness.AcceptDifficulty(normal);
            lobbyReadiness.ApplyReadyVote(2, true);
            panel.ruleCustom.Click();
            check(trace == "push layout tab " && panel.ruleDraft.Equals(normal) && dfGUIManager.current == panel.ruleDialog
                && panel.ruleDialog.IsVisible, "open authoritative draft then layout before focus");
            panel.ruleDraft = hard;
            RefreshGuestDraft(port, port.Difficulty);
            trace = "";
            panel.ruleApply.Click();
            check(trace == "reset send publish save pop focus " && sentRules.Equals(hard) && sentReady == 0 && sentRevision == 1,
                "changed draft sends committed rules before publish, save and dismissal");
            lobbyReadiness.ApplyReadyVote(2, true);
            trace = "";
            panel.ruleCustom.Click();
            panel.ruleApply.Click();
            check(trace == "push layout tab save pop focus " && lobbyReadiness.Ready == 2 && lobbyConfigRevision == 1,
                "unchanged draft persists without a new snapshot or vote reset");
            panel.ruleCustom.Click();
            panel.ruleDraft = normal;
            IsClient = true;
            trace = "";
            panel.ruleApply.Click();
            check(trace == "" && panel.ruleDialog.IsVisible && dfGUIManager.current == panel.ruleDialog && panel.ruleDraft.Equals(normal),
                "authority lost before click keeps draft and modal without writes or focus");
            RefreshGuestDraft(port, port.Difficulty);
            check(panel.ruleDraft.Equals(hard), "guest refresh uses latest host settings");
            IsClient = false;
            panel.ruleDraft = normal;
            panel.ruleCancel.Click();
            check(trace == "pop focus " && lobbyDifficulty.Equals(hard) && lobbyReadiness.Ready == 2 && lobbyConfigRevision == 1,
                "cancel discards local edit without saving or sending");
        }

        bool allowMidRunJoin = true;
        internal class Port
        {
            internal bool IsClient, Hosting, PreHostMenu, SteamHasLobby, SessionStarted;
            internal string Trace = "";
            internal bool SteamIsHostSide() { return Hosting; }
            internal void LogBoth(string message) { Trace += "toggle "; }
            internal void SetSteamRoomJoinable(bool open, string phase) { Trace += open + ":" + phase + " "; }
        }

        internal void Exercise(Action<bool,string> check)
        {
            RunDifficultyRules custom = RunDifficultyRules.CreateNormal();
            custom.MobHpBps = 15500;
            custom.ChallengeMode = 2;
            custom.Flags |= RunDifficultyRules.FlagRainbow | RunDifficultyRules.FlagTurbo | RunDifficultyRules.FlagBlessedHint;
            lobbyReadiness.AcceptDifficulty(custom.NormalizedForLobby());
            lobbyReadiness.ApplyReadyVote(2, true);
            IsClient = true;
            ChangeRulePreset(1);
            ToggleLobbyDifficultyFlag(RunDifficultyRules.FlagElites);
            check(!TryCommitHostLobbyDifficulty(custom, true) && trace == "", "guest writes rejected");
            IsClient = false;
            lobbyStage = 1;
            ChangeRulePreset(-1);
            lobbyStage = 0;
            var invalid = custom;
            invalid.ChallengeMode = 3;
            check(!TryCommitHostLobbyDifficulty(invalid, true) && trace == "" && lobbyConfigRevision == 0, "departing and invalid edits");
            check(lobbyDifficulty.Equals(custom.NormalizedForLobby()) && lobbyReadiness.Ready == 2, "rejection preserves rules and votes");
            ChangeRulePreset(-1);
            check(lobbyReadiness.Ready == 0 && lobbyDifficulty.ClassifyPreset() == DifficultyPresetId.Hell && lobbyDifficulty.ChallengeMode == 2
                && (lobbyDifficulty.Flags & 0x70) == 0x70 && trace == "reset send publish ", "custom previous retains modes");
            trace = "";
            check(TryCommitHostLobbyDifficulty(lobbyDifficulty, true) && trace == "save " && lobbyConfigRevision == 1, "unchanged draft only persists");
            trace = "";
            check(TryCommitHostLobbyDifficulty(custom, true) && trace == "reset send publish save ", "publish before persist");
            SteamHasLobby = false;
            trace = "";
            ChangeRulePreset(1);
            check(lobbyDifficulty.ClassifyPreset() == DifficultyPresetId.Normal && trace == "reset send ", "custom next without steam");
            bool previous = lobbyDifficulty.HasFlag(RunDifficultyRules.FlagElites);
            ToggleLobbyDifficultyFlag(RunDifficultyRules.FlagElites);
            check(lobbyDifficulty.HasFlag(RunDifficultyRules.FlagElites) != previous && lobbyConfigRevision == 4, "flag uses latest state");

            var port = new Port { IsClient = true, PreHostMenu = true };
            ToggleAllowMidRunJoin(port);
            check(allowMidRunJoin && port.Trace == "", "client cannot edit join policy");
            port.IsClient = false;
            ToggleAllowMidRunJoin(port);
            check(!allowMidRunJoin && port.Trace == "toggle ", "setup toggles without publication");
            port.PreHostMenu = false;
            port.Hosting = port.SteamHasLobby = true;
            ToggleAllowMidRunJoin(port);
            port.SessionStarted = true;
            ToggleAllowMidRunJoin(port);
            check(!allowMidRunJoin && port.Trace == "toggle toggle True:lobby toggle False:in_run ", "publish current phase without layout");
        }
    }

    internal static class DifficultyLobbyTests
    {
        private static int checks, failures;

        private static void Check(bool ok, string name)
        {
            checks++;
            if (ok) return;
            failures++;
            Console.Error.WriteLine("FAIL " + name);
        }

        private static void CheckConfig(RunDifficultyRules r)
        {
            string raw = r.ToConfigString();
            RunDifficultyRules parsed;
            Check(RunDifficultyRules.TryParseConfigString(raw, out parsed)
                && parsed.Equals(r), "config round trip " + r.PresetId);
            Check(!RunDifficultyRules.TryParseConfigString(raw + "!", out parsed), "config invalid tail");
            Check(!RunDifficultyRules.TryParseConfigString(raw.Substring(0, raw.Length / 2), out parsed),
                "config truncated");
        }

        private static void CheckTier(RunDifficultyRules r, int tier, string label)
        {
            Check(r.EvaluateRewardTier() == tier, label + " reward");
            Check(r.NormalizedForLobby().ShellBudgetBps == 10000 + tier * 1000, label + " budget");
        }

        private static void Presets()
        {
            RunDifficultyRules n = RunDifficultyRules.CreateNormal();
            RunDifficultyRules h = RunDifficultyRules.CreateHard();
            RunDifficultyRules x = RunDifficultyRules.CreateHell();
            Check(n.Flags == 1 && n.MobHpBps == 10000 && n.BossHpBps == 10000
                && n.MobMoveBps == 10000 && n.MobAttackRateBps == 10000 && n.BossIntervalBps == 10000
                && n.MobJamPp == 0 && n.BossJamPp == 0 && n.DuoRescueMs == 3000 && n.TeamRescueMs == 3000
                && n.RescueHalfHearts == 2 && n.RescueArmor == 2 && n.BossReviveHalfHearts == 255
                && n.BossReviveArmor == 255, "normal fields");
            Check(h.Flags == 7 && h.MobHpBps == 11500 && h.BossHpBps == 12000
                && h.MobMoveBps == 10500 && h.MobAttackRateBps == 11000 && h.BossIntervalBps == 9500
                && h.MobJamPp == 5 && h.BossJamPp == 25 && h.DuoRescueMs == 3000 && h.TeamRescueMs == 3500
                && h.RescueHalfHearts == 1 && h.RescueArmor == 1 && h.BossReviveHalfHearts == 2
                && h.BossReviveArmor == 2, "hard fields");
            Check(x.Flags == 15 && x.MobHpBps == 13000 && x.BossHpBps == 14000
                && x.MobMoveBps == 11000 && x.MobAttackRateBps == 12000 && x.BossIntervalBps == 9000
                && x.MobJamPp == 12 && x.BossJamPp == 100 && x.DuoRescueMs == 3500 && x.TeamRescueMs == 4000
                && x.RescueHalfHearts == 1 && x.RescueArmor == 1 && x.BossReviveHalfHearts == 1
                && x.BossReviveArmor == 1, "hell fields");

            RunDifficultyRules[] presets = { n, h, x };
            for (int i = 0; i < presets.Length; i++)
            {
                RunDifficultyRules r = presets[i];
                DifficultyPresetId id = (DifficultyPresetId)i;
                string reason;
                Check(r.SchemaVersion == 1 && r.PayloadLength == 32 && r.ChallengeMode == 0
                    && r.ActiveFloorPlayerCount == 0 && r.PresetId == i && r.TryValidate(false, out reason),
                    id + " lobby header");
                Check(r.MobShotSpeedBps == 10000 && r.BossShotSpeedBps == 10000
                    && r.ShellBudgetBps == 10000 + 1000 * i, id + " shot speeds and budget");
                Check(r.Equals(RunDifficultyRules.CreatePreset(id)) && r.ClassifyPreset() == id, id + " factory");
                CheckTier(r, i, id.ToString());
                CheckConfig(r);
                r.MobShotSpeedBps += 500;
                Check(r.ClassifyPreset() == DifficultyPresetId.Custom && !r.EqualsCoreDifficulty(presets[i]),
                    id + " one changed field");
                Check(r.NormalizedForLobby().Equals(presets[i]), id + " unused speed keeps rewards and preset");
                r.MobShotSpeedBps -= 500;
                Check(r.ClassifyPreset() == id, id + " restored");
                r.ActiveFloorPlayerCount = 4;
                r.ChallengeMode = 2;
                r.SetFlag(RunDifficultyRules.FlagRainbow, true);
                Check(r.EqualsCoreDifficulty(presets[i]) && r.ClassifyPreset() == id, id + " modes excluded");
                r.BossShotSpeedBps = 9000;
                r.PresetId = 3;
                r.ShellBudgetBps = 0;
                r = r.NormalizedForLobby();
                Check(r.ActiveFloorPlayerCount == 0 && r.PresetId == i && r.BossShotSpeedBps == 10000
                    && r.ShellBudgetBps == presets[i].ShellBudgetBps, id + " derived fields");
            }
            RunDifficultyRules legacy = n;
            legacy.MobShotSpeedBps = 8000;
            legacy.BossIntervalBps = 12000;
            legacy.PresetId = (byte)DifficultyPresetId.Custom;
            CheckConfig(legacy);
            Check(legacy.NormalizedForLobby().Equals(n), "legacy controls normalize before rewards");
            legacy.BossIntervalBps = 8000;
            legacy.SetFlag(RunDifficultyRules.FlagEnhancedBoss, true);
            RunDifficultyRules edited = legacy.NormalizedForLobby();
            Check(edited.BossIntervalBps == 8000 && edited.PresetId == (byte)DifficultyPresetId.Custom,
                "shorter enhanced interval preserved");
            RunDifficultyRules bad;
            Check(!RunDifficultyRules.TryParseConfigString("", out bad), "empty preference");
            Check(!RunDifficultyRules.TryParseConfigString("broken", out bad), "broken preference");
        }

        private static void Scaling()
        {
            float[] hp = { 1f, 1.15f, 1.35f, 1.50f };
            float[] dps = { 1f, 1.35f, 1.70f, 2f };
            float[] mob = { 1.15f, 1.3225f, 1.5525f, 1.725f };
            float[] boss = { 1.20f, 1.38f, 1.62f, 1.80f };
            RunDifficultyRules r = RunDifficultyRules.CreateHard();
            foreach (bool on in new bool[] { false, true })
            {
                r.SetFlag(RunDifficultyRules.FlagScaleByPlayers, on);
                for (int players = 1; players <= 4; players++)
                {
                    int i = on ? players - 1 : 0;
                    string label = "players=" + players + " scaling=" + on;
                    Check(Math.Abs(RunDifficultyRules.GetPlayerHealthScale(players, on) - hp[i]) < 0.0001f, label + " hp");
                    Check(Math.Abs(RunDifficultyRules.GetBossDpsCapScale(players, on) - dps[i]) < 0.0001f, label + " dps");
                    Check(Math.Abs(r.ComputeEffectiveMobHpMultiplier(players) - mob[i]) < 0.0001f, label + " mob");
                    Check(Math.Abs(r.ComputeEffectiveBossHpMultiplier(players) - boss[i]) < 0.0001f, label + " boss");
                }
            }
        }

        private static void Rewards()
        {
            // Exactly one step easier than each cutoff. Shared minima drop both tiers to normal.
            for (int tier = 1; tier <= 2; tier++)
            {
                RunDifficultyRules p = RunDifficultyRules.CreatePreset((DifficultyPresetId)tier);
                string label = "tier " + tier + " ";
                RunDifficultyRules r = p;
                r.MobHpBps -= 500; CheckTier(r, tier - 1, label + "mob hp");
                r = p; r.BossHpBps -= 500; CheckTier(r, tier - 1, label + "boss hp");
                r = p; r.MobMoveBps -= 500; CheckTier(r, tier - 1, label + "move");
                r = p; r.MobAttackRateBps -= 500; CheckTier(r, tier - 1, label + "attack");
                r = p; r.BossIntervalBps += 500; CheckTier(r, tier - 1, label + "interval");
                r = p; r.MobJamPp--; CheckTier(r, tier - 1, label + "mob jam");
                r = p; r.BossJamPp--; CheckTier(r, tier - 1, label + "boss jam");
                r = p; r.DuoRescueMs -= 500; CheckTier(r, tier - 1, label + "duo");
                r = p; r.TeamRescueMs -= 500; CheckTier(r, tier - 1, label + "team");
                r = p; r.RescueHalfHearts++; CheckTier(r, 0, label + "rescue health");
                r = p; r.RescueArmor++; CheckTier(r, 0, label + "rescue armor");
                r = p; r.BossReviveHalfHearts++; CheckTier(r, tier - 1, label + "revive health");
                r = p; r.BossReviveArmor++; CheckTier(r, tier - 1, label + "revive armor");
                r = p; r.BossReviveHalfHearts = r.BossReviveArmor = 255; CheckTier(r, 0, label + "vanilla");
                foreach (byte bit in new byte[] { 1, 2, 4 })
                {
                    r = p; r.SetFlag(bit, false); CheckTier(r, 0, label + "missing flag " + bit);
                }
            }
            RunDifficultyRules custom = RunDifficultyRules.CreateHell();
            custom.SetFlag(RunDifficultyRules.FlagForceJamEligibleBoss, false);
            CheckTier(custom, 1, "force jam off");
            custom = RunDifficultyRules.CreateHell();
            custom.MobHpBps = custom.BossHpBps = 5000;
            CheckTier(custom, 0, "half health");
            custom.MobHpBps = custom.BossHpBps = 30000;
            custom.BossIntervalBps = 8000;
            CheckTier(custom, 2, "above hell");
            custom = custom.NormalizedForLobby();
            Check(custom.PresetId == 3, "hardcore custom");
            CheckConfig(custom);
        }

        private static bool Read(byte[] bytes, int length, bool run, out RunDifficultyRules result)
        {
            string reason;
            return DifficultyRulesWire.TryRead(bytes, 0, length, run, out result, out reason);
        }

        private static void Reject(byte[] good, int index, byte value, string label)
        {
            byte[] bad = (byte[])good.Clone();
            bad[index] = value;
            RunDifficultyRules result;
            Check(!Read(bad, 32, false, out result), "reject " + label);
        }

        private static void Wire()
        {
            // Independent hard preset, little endian (plan section 3.2).
            byte[] golden = {
                1, 32, 1, 7, 0, 0, 0xEC, 0x2C, 0xE0, 0x2E, 0x04, 0x29, 0xF8, 0x2A, 0x10, 0x27,
                0x1C, 0x25, 0x10, 0x27, 0xB8, 0x0B, 0xAC, 0x0D, 0xF8, 0x2A, 5, 25, 1, 1, 2, 2
            };
            RunDifficultyRules hard = RunDifficultyRules.CreateHard(), result;
            byte[] actual = new byte[32];
            DifficultyRulesWire.Write(actual, 0, hard);
            Check(DifficultyRulesWire.ByteLength == 32 && BitConverter.ToString(actual) == BitConverter.ToString(golden),
                "hard golden write");
            Check(Read(golden, 32, false, out result) && result.Equals(hard), "hard golden read");
            Check(!Read(golden, 31, false, out result), "short declared slice");
            Check(!Read(new byte[31], 32, false, out result), "short buffer");
            Check(!Read(golden, 32, true, out result), "run requires players");
            for (byte n = 1; n <= 5; n++)
            {
                actual[5] = n;
                Check(!Read(actual, 32, false, out result), "lobby count " + n);
                Check(Read(actual, 32, true, out result) == (n <= 4), "run count " + n);
            }
            Reject(golden, 0, 2, "schema");
            Reject(golden, 1, 31, "payload length");
            Reject(golden, 2, 4, "preset enum");
            Reject(golden, 2, 3, "preset mismatch");
            Reject(golden, 3, 135, "reserved flag");
            Reject(golden, 4, 3, "challenge");
            Reject(golden, 24, 0, "budget");
            // Keep the packet Custom with normal rewards so unrelated derived-field checks
            // cannot mask a missing range or step check.
            RunDifficultyRules custom = RunDifficultyRules.CreateNormal();
            custom.MobMoveBps = 7500;
            custom.BossHpBps = 5000;
            custom = custom.NormalizedForLobby();
            DifficultyRulesWire.Write(actual, 0, custom);
            Check(Read(actual, 32, false, out result) && result.Equals(custom), "custom lower bounds");
            Reject(actual, 6, 17, "hp off step");
            Reject(actual, 9, 18, "boss hp below minimum");
            Reject(actual, 10, 77, "move off step");
            Reject(actual, 12, 17, "attack off step");
            Reject(actual, 14, 17, "shot off step");
            Reject(actual, 16, 17, "interval off step");
            Reject(actual, 18, 17, "fixed boss shot");
            Reject(actual, 20, 185, "duo off step");
            Reject(actual, 22, 185, "team off step");
            Reject(actual, 26, 101, "mob jam");
            Reject(actual, 27, 101, "boss jam");
            Reject(actual, 28, 0, "rescue health");
            Reject(actual, 29, 5, "rescue armor");
            Reject(actual, 30, 0, "revive health");
            Reject(actual, 31, 5, "revive armor");
        }

        public static int Main()
        {
            Presets();
            Scaling();
            Rewards();
            Wire();
            new EtgMultiplayerPlugin().Exercise(Check);
            new EtgMultiplayerPlugin().ExerciseDialog(Check);
            new EtgMultiplayerPlugin().ExerciseSliders(Check);
            Console.WriteLine("DIFFICULTY_LOBBY checks={0} passed={1} failed={2}", checks, checks - failures, failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
