using System;
using System.Collections.Generic;
using System.Net;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public sealed class NetworkAddressTextbox : dfTextbox, IDFMultiRender
    {
        private int editFrame = -1;
        private KeyCode editKey;
        private KeyCode heldEditKey;
        private float nextEditRepeat;

        public override void Update()
        {
            base.Update();
            if (dfGUIManager.ActiveControl != this || !IsVisible || !IsEnabled || ReadOnly)
            {
                heldEditKey = KeyCode.None;
                return;
            }
            // dfInputManager discards '\b'; very short presses may only survive in inputString.
            bool backspaceText = Input.inputString.IndexOf('\b') >= 0;
            KeyCode key = Input.GetKey(KeyCode.Backspace) || backspaceText ? KeyCode.Backspace
                : Input.GetKey(KeyCode.Delete) ? KeyCode.Delete : KeyCode.None;
            if (key == KeyCode.None) { heldEditKey = key; return; }
            bool first = heldEditKey != key;
            if (first || backspaceText || Time.unscaledTime >= nextEditRepeat)
            {
                ApplyEditKey(key, Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl));
                nextEditRepeat = Time.unscaledTime + (first ? 0.4f : 0.05f);
            }
            heldEditKey = key;
        }

        internal bool ApplyEditKey(KeyCode key, bool control)
        {
            if (key != KeyCode.Backspace && key != KeyCode.Delete) return false;
            if (ReadOnly || !IsEnabled) return false;
            if (editFrame == Time.frameCount && editKey == key) return true;
            editFrame = Time.frameCount;
            editKey = key;
            if (SelectionLength > 0)
            {
                ExpandSelection(SelectionStart, SelectionEnd);
                DeleteSelection();
            }
            else
            {
                int cursor = CursorIndex;
                if (control)
                {
                    if (cursor > 0 && cursor < text.Length && char.IsSurrogatePair(text, cursor - 1))
                        CursorIndex += key == KeyCode.Backspace ? 1 : -1;
                    if (key == KeyCode.Backspace) DeletePreviousWord(); else DeleteNextWord();
                }
                else if (ExpandSelection(key == KeyCode.Backspace ? Math.Max(0, cursor - 1) : cursor,
                    key == KeyCode.Delete ? Math.Min(text.Length, cursor + 1) : cursor)) DeleteSelection();
                else if (key == KeyCode.Backspace) DeletePreviousChar(); else DeleteNextChar();
            }
            return true;
        }

        private bool ExpandSelection(int start, int end)
        {
            int originalStart = start, originalEnd = end;
            ExpandSurrogatePairSelection(text, ref start, ref end);
            if (start == originalStart && end == originalEnd) return false;
            SelectionEnd = end;
            SelectionStart = start;
            return true;
        }

        private static void ExpandSurrogatePairSelection(string value, ref int start, ref int end)
        {
            if (start > 0 && start < value.Length && char.IsSurrogatePair(value, start - 1)) start--;
            if (end > 0 && end < value.Length && char.IsSurrogatePair(value, end - 1)) end++;
        }

        internal void PrepareInsertion()
        {
            if (SelectionLength > 0) ExpandSelection(SelectionStart, SelectionEnd);
            else if (CursorIndex > 0 && CursorIndex < text.Length
                && char.IsSurrogatePair(text, CursorIndex - 1)) CursorIndex--;
        }

        internal string SelectedTextWithSurrogatePairs()
        {
            int start = SelectionStart, end = SelectionEnd;
            ExpandSurrogatePairSelection(text, ref start, ref end);
            return text.Substring(start, end - start);
        }

        public new void PasteAtCursor(string value)
        {
            PrepareInsertion();
            if (!HasSurrogate(text) && !HasSurrogate(value))
            {
                base.PasteAtCursor(value);
                return;
            }
            DeleteSelection();
            int cursor = CursorIndex;
            System.Text.StringBuilder insertion = new System.Text.StringBuilder();
            foreach (char character in value)
                if (character >= ' ') insertion.Append(character);
            string next = text.Substring(0, cursor) + insertion.ToString() + text.Substring(cursor);
            int length = Math.Min(MaxLength, next.Length);
            if (length > 0 && char.IsHighSurrogate(next[length - 1])) length--;
            text = next.Substring(0, length);
            CursorIndex = cursor + insertion.Length;
            OnTextChanged();
            Invalidate();
        }

        private static bool HasSurrogate(string value)
        {
            foreach (char character in value) if (char.IsSurrogate(character)) return true;
            return false;
        }

        public new dfList<dfRenderData> RenderMultiple()
        {
            dfList<dfRenderData> buffers = base.RenderMultiple();
            // Native bitmap textboxes otherwise use the background atlas for glyphs.
            if (buffers != null && buffers.Count > 1 && Font != null) buffers[1].Material = Font.Material;
            return buffers;
        }

        // dfGUI 的组合键 KeyDown 分发（dfInputManager.processKeyEvent）在本构建**没有调用方**；
        // 真实游戏里键盘唯一到达控件的通路是 processKeyboard() 派发的 OnKeyPress，而 Ctrl 组合键
        // 在那里以 ASCII 控制字符出现（Ctrl+V='\x16'、C='\x03'、X='\x18'、A='\x01'）。
        // 基类 dfTextbox 只在 OnKeyDown 里处理组合键且走失效的 dfClipboardHelper——所以真机
        // Ctrl+V/C/X/A 什么都不发生（2026-09-19 用户实测）。这里两层都接管，执行体统一进
        // 插件的 AddressClipboardShortcut（Win32 剪贴板 + 帧号去重）。
        public override void OnKeyPress(dfKeyEventArgs args)
        {
            EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
            if (args != null && plugin != null && plugin.AddressClipboardShortcut(this, args.Character))
            {
                args.Use();
                return;
            }
            if (args != null && !args.Used && !ReadOnly && !char.IsControl(args.Character))
                PrepareInsertion();
            base.OnKeyPress(args);
        }

        public override void OnKeyDown(dfKeyEventArgs args)
        {
            if (args != null && ApplyEditKey(args.KeyCode, args.Control))
            {
                args.Use();
                return;
            }
            EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
            if (args != null && !ReadOnly && plugin != null)
            {
                char kind = args.Control ? (args.KeyCode == KeyCode.V ? '\x16'
                    : args.KeyCode == KeyCode.A ? '\x01'
                    : args.KeyCode == KeyCode.C ? '\x03'
                    : args.KeyCode == KeyCode.X ? '\x18' : '\0')
                    : args.Shift && args.KeyCode == KeyCode.Insert ? '\x16' : '\0';
                if (kind != '\0' && plugin.AddressClipboardShortcut(this, kind))
                {
                    args.Use();
                    return;
                }
            }
            base.OnKeyDown(args);
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        // ---- 大厅控件（CreateNativeNetworkMenu 里懒建一次）------------------------
        private readonly EtgMultiplayer.SteamBoardControlCacheCore steamBoardCache = new EtgMultiplayer.SteamBoardControlCacheCore();
        private dfButton networkMidRunJoinButton;
        private dfButton networkFriendlyGoopButton;
        private dfButton networkLanCopyButton;
        private dfButton networkLanSwitchButton;
        // 单设备预览：cfgDebugFakeJoin 打开后 F7/F8 增减假人格子（只改显示，不进会话）。
        private int steamBoardFakeCount;

        private LobbyFrame ruleCard;
        private dfLabel ruleChallenge;

        internal sealed class LobbyPanelState
        {
            // 每格是一张带框卡片：Fill 盖住原字，Edge 是 1 像素描边；顶上有槽位色和「重连中」标签。
            public EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort.Frame[] steamBoardCards;
            public dfTextureSprite[] steamBoardSlotStrip;
            public dfTextureSprite[] steamBoardChipBg;
            public dfLabel[] steamBoardChipText;
            public float lanCopyFeedbackUntil;
            public bool steamBoardUsingFallback;

            public EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort.Frame ruleDialogFrame;
            public dfLabel ruleTitle, rulePlayers, rulePreset, ruleSummary, rulePreview, ruleDraftPreview, ruleAttackHint;
            public dfButton rulePrevious, ruleNext, ruleCustom, ruleCancel, ruleApply, ruleReset;
            public readonly dfButton[] ruleChecks = new dfButton[3], ruleTabs = new dfButton[4],
                ruleLoads = new dfButton[3], ruleMinus = new dfButton[6], rulePlus = new dfButton[6];
            public dfPanel ruleDialog;
            public RunDifficultyRules ruleDraft;
            public DifficultyPresetId ruleTemplate;
            public int rulePage;
            public RuleStep[][] rulePages;
            internal readonly EtgMultiplayer.LobbyBoardPresentation Presentation = new EtgMultiplayer.LobbyBoardPresentation();
        }

        private readonly LobbyPanelState lobbyPanelState = new LobbyPanelState();
        // ruleNames 留在插件上，后续初始化器也留在这里，保持原始构造次序。
        private readonly dfLabel[] ruleNames = new dfLabel[6], ruleValues = new dfLabel[6];
        private readonly byte[] ruleBits = { RunDifficultyRules.FlagScaleByPlayers,
            RunDifficultyRules.FlagEnhancedBoss, RunDifficultyRules.FlagElites };
        private readonly EtgMultiplayer.LobbyNavigation ruleNavigation = new EtgMultiplayer.LobbyNavigation();

        internal enum RuleUnit { Switch, Percent, Time, Number, Revive }

        internal sealed class RuleStep
        {
            public readonly string English, Chinese;
            public readonly int Min, Max, Step;
            public readonly RuleUnit Unit;
            public readonly System.Func<int> Read;
            public readonly System.Action<int> Write;

            public RuleStep(string en, string zh, int min, int max, int step, RuleUnit unit,
                System.Func<int> read, System.Action<int> write)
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

        // Board UI gets its menu controls and session operations through this port.
        internal struct LobbyBoardPort
        {
            private readonly EtgMultiplayer.EtgMultiplayerPlugin owner;
            internal LobbyBoardPort(EtgMultiplayer.EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal KickTarget KickCandidate(LobbyBoardEntry entry) { return owner.FindKickTarget(entry.LanSlot, entry.SteamId); }
            internal void KickMember(KickTarget target) { owner.RemoveLobbyMember(target); }

            // Keep chrome's private types behind the port, including on branches without a shared chrome core.
            internal struct Frame
            {
                private readonly LobbyFrame value;
                internal Frame(object value) { this.value = (LobbyFrame)value; }
                internal object Handle { get { return value; } }
                internal bool HasValue { get { return value != null; } }
                internal dfTextureSprite Fill { get { return value.Fill; } }
            }
            internal enum ButtonKind
            {
                Primary = (int)LobbyButtonKind.Primary, Secondary = (int)LobbyButtonKind.Secondary,
                Danger = (int)LobbyButtonKind.Danger, Selected = (int)LobbyButtonKind.Selected
            }
            internal enum CheckState
            {
                Unchecked = (int)LobbyCheckState.Unchecked, Checked = (int)LobbyCheckState.Checked,
                Pending = (int)LobbyCheckState.Pending
            }
            internal enum View
            {
                Closed = (int)NetworkMenuView.Closed, Choose = (int)NetworkMenuView.Choose, Steam = (int)NetworkMenuView.Steam,
                SteamCreate = (int)NetworkMenuView.SteamCreate, SteamBrowser = (int)NetworkMenuView.SteamBrowser,
                Join = (int)NetworkMenuView.Join, Connecting = (int)NetworkMenuView.Connecting
            }
            internal bool allowMidRunJoin { get { return owner.allowMidRunJoin; } }
            internal int boundPort { get { return owner.boundPort; } }
            internal BepInEx.Configuration.ConfigEntry<bool> cfgDebugFakeJoin { get { return owner.cfgDebugFakeJoin; } }
            internal System.Collections.Generic.List<string> foyerLanAddresses { get { return owner.foyerLanAddresses; } }
            internal EtgMultiplayer.FoyerLobbyNavigationCore foyerLobbySelection { get { return owner.foyerLobbySelection; } }
            internal static UnityEngine.Color32 LobbyCoral { get { return EtgMultiplayer.EtgMultiplayerPlugin.LobbyCoral; } }
            internal static UnityEngine.Color32 LobbyGreen { get { return EtgMultiplayer.EtgMultiplayerPlugin.LobbyGreen; } }
            internal static UnityEngine.Color32 LobbyInk { get { return EtgMultiplayer.EtgMultiplayerPlugin.LobbyInk; } }
            internal static UnityEngine.Color32 LobbyMuted { get { return EtgMultiplayer.EtgMultiplayerPlugin.LobbyMuted; } }
            internal EtgMultiplayer.LobbyPanelInputSessionCore lobbyPanelInput { get { return owner.lobbyPanelInput; } }
            internal EtgMultiplayer.EtgMultiplayerPlugin.LobbyPanelState lobbyPanelState { get { return owner.lobbyPanelState; } }
            internal static UnityEngine.Color32 LobbySky { get { return EtgMultiplayer.EtgMultiplayerPlugin.LobbySky; } }
            internal static int MaxPeers { get { return EtgMultiplayer.EtgMultiplayerPlugin.MaxPeers; } }
            internal EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort.Frame menuDetailFrame { get { return new Frame(owner.menuDetailFrame); } }
            internal dfTextbox networkAddressInput { get { return owner.networkAddressInput; } }
            internal dfButton networkFriendlyGoopButton { get { return owner.networkFriendlyGoopButton; } set { owner.networkFriendlyGoopButton = value; } }
            internal dfButton networkLanCopyButton { get { return owner.networkLanCopyButton; } set { owner.networkLanCopyButton = value; } }
            internal dfButton networkLanSwitchButton { get { return owner.networkLanSwitchButton; } set { owner.networkLanSwitchButton = value; } }
            internal EtgMultiplayer.LobbyNavigation networkLobbyNavigation { get { return owner.networkLobbyNavigation; } }
            internal dfPanel networkMenu { get { return owner.networkMenu; } }
            internal EtgMultiplayer.NetworkMenuJoinViewCore networkMenuJoinView { get { return owner.networkMenuJoinView; } }
            internal EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort.View networkMenuView { get { return (View)owner.networkMenuView; } }
            internal dfButton networkMidRunJoinButton { get { return owner.networkMidRunJoinButton; } set { owner.networkMidRunJoinButton = value; } }
            internal dfButton networkSteamFriendsButton { get { return owner.networkSteamFriendsButton; } }
            internal dfButton networkSteamHostButton { get { return owner.networkSteamHostButton; } }
            internal dfButton networkSteamJoinButton { get { return owner.networkSteamJoinButton; } }
            internal dfLabel networkSteamMembers { get { return owner.networkSteamMembers; } }
            internal dfButton networkSteamPublicButton { get { return owner.networkSteamPublicButton; } }
            internal dfButton networkSteamStartButton { get { return owner.networkSteamStartButton; } }
            internal dfLabel networkSteamStatus { get { return owner.networkSteamStatus; } }
            internal byte[] ruleBits { get { return owner.ruleBits; } }
            internal EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort.Frame ruleCard { get { return new Frame(owner.ruleCard); } set { owner.ruleCard = (LobbyFrame)value.Handle; } }
            internal dfLabel ruleChallenge { get { return owner.ruleChallenge; } set { owner.ruleChallenge = value; } }
            internal dfLabel[] ruleNames { get { return owner.ruleNames; } }
            internal EtgMultiplayer.LobbyNavigation ruleNavigation { get { return owner.ruleNavigation; } }
            internal dfLabel[] ruleValues { get { return owner.ruleValues; } }
            internal EtgMultiplayer.SteamBoardControlCacheCore steamBoardCache { get { return owner.steamBoardCache; } }
            internal float steamBoardCopyFeedbackUntil { get { return owner.steamBoardCopyFeedbackUntil; } set { owner.steamBoardCopyFeedbackUntil = value; } }
            internal int steamBoardFakeCount { get { return owner.steamBoardFakeCount; } set { owner.steamBoardFakeCount = value; } }
            internal EtgMultiplayer.SteamLobbySession steamLobby { get { return owner.steamLobby; } }
            internal struct DifficultyView
            {
                internal readonly RunDifficultyRules Rules;
                internal readonly bool Ready, Editable;

                internal DifficultyView(EtgMultiplayerPlugin plugin)
                {
                    Rules = plugin.lobbyDifficulty;
                    Ready = plugin.lobbyDifficultyKnown;
                    Editable = plugin.CanLocalHostEditLobbyDifficulty();
                }
            }

            internal DifficultyView Difficulty { get { return new DifficultyView(owner); } }
            internal dfButton CreateNetworkMenuButton(string name, MouseEventHandler action) { return owner.CreateNetworkMenuButton(name, action); }
            internal dfLabel CreateNetworkMenuLabel(string name) { return owner.CreateNetworkMenuLabel(name); }
            internal static string FitLobbyLabel(dfLabel label, string value) { return EtgMultiplayer.EtgMultiplayerPlugin.FitLobbyLabel(label, value); }
            internal string FormatDifficultyPresetLabel(byte presetCode) { return owner.FormatDifficultyPresetLabel(presetCode); }
            internal int GetLobbyPreviewPlayerCount() { return owner.GetLobbyPreviewPlayerCount(); }
            internal void LayoutMenuPresentation() { owner.LayoutMenuPresentation(); }
            internal void LobbyActionStyle(dfButton button, EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort.ButtonKind kind, string sprite = null, bool browser = false, bool iconOnly = false) { owner.LobbyActionStyle(button, (LobbyButtonKind)kind, sprite, browser, iconOnly); }
            internal bool LobbyAdmissionsClear() { return owner.LobbyAdmissionsClear(); }
            internal static void LobbyButtonStyle(dfButton button, dfAtlas atlas, string fill, EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort.ButtonKind kind) { EtgMultiplayer.EtgMultiplayerPlugin.LobbyButtonStyle(button, atlas, fill, (LobbyButtonKind)kind); }
            internal static void LobbyFrameColors(EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort.Frame frame, UnityEngine.Color32 edge, UnityEngine.Color32 fill) { EtgMultiplayer.EtgMultiplayerPlugin.LobbyFrameColors((LobbyFrame)frame.Handle, edge, fill); }
            internal static void LobbyHeading(dfLabel label, float pixels) { EtgMultiplayer.EtgMultiplayerPlugin.LobbyHeading(label, pixels); }
            internal static dfTextureSprite LobbyImage(dfPanel parent, string name, UnityEngine.Texture texture, UnityEngine.Color color) { return EtgMultiplayer.EtgMultiplayerPlugin.LobbyImage(parent, name, texture, color); }
            internal static void LobbyLabelStyle(dfLabel label, float pixels) { EtgMultiplayer.EtgMultiplayerPlugin.LobbyLabelStyle(label, pixels); }
            internal static float LobbyLine(float s) { return EtgMultiplayer.EtgMultiplayerPlugin.LobbyLine(s); }
            internal static EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort.Frame LobbyMakeFrame(dfPanel parent, string name, UnityEngine.Color32 edge, UnityEngine.Color32 fill, bool rivets) { return new Frame(EtgMultiplayer.EtgMultiplayerPlugin.LobbyMakeFrame(parent, name, edge, fill, rivets)); }
            internal static void LobbyPlace(dfControl control, float x, float y, float w, float h, float s) { EtgMultiplayer.EtgMultiplayerPlugin.LobbyPlace(control, x, y, w, h, s); }
            internal static void LobbyPlaceFrame(EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort.Frame frame, float x, float y, float w, float h, float s) { EtgMultiplayer.EtgMultiplayerPlugin.LobbyPlaceFrame((LobbyFrame)frame.Handle, x, y, w, h, s); }
            internal static void LobbyPlaceRaw(dfControl control, float x, float y, float w, float h) { EtgMultiplayer.EtgMultiplayerPlugin.LobbyPlaceRaw(control, x, y, w, h); }
            internal static void LobbyShowFrame(EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort.Frame frame, bool visible) { EtgMultiplayer.EtgMultiplayerPlugin.LobbyShowFrame((LobbyFrame)frame.Handle, visible); }
            internal UnityEngine.Texture2D LobbySprite(string name, bool browser) { return owner.LobbySprite(name, browser); }
            internal static string MenuText(string english, string chinese) { return EtgMultiplayer.EtgMultiplayerPlugin.MenuText(english, chinese); }
            internal void ScanFoyerLanAddresses() { owner.ScanFoyerLanAddresses(); }
            internal void SetLobbyCheck(dfButton button, EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort.CheckState state, string caption, bool enabled) { owner.SetLobbyCheck(button, (LobbyCheckState)state, caption, enabled); }
            internal void SetVisibilitySegments(bool enabled) { owner.SetVisibilitySegments(enabled); }
            internal static UnityEngine.Color SlotColor(int slot) { return EtgMultiplayer.EtgMultiplayerPlugin.SlotColor(slot); }
            internal bool SteamIsHostSide() { return owner.SteamIsHostSide(); }
            internal bool SteamVisibilityChangeAvailable() { return owner.SteamVisibilityChangeAvailable(); }
            internal EtgMultiplayer.LobbyBoardEntry[] TeamRoomEntries() { return owner.TeamRoomEntries(); }
            internal string TeamRoomNoticeText() { return owner.TeamRoomNoticeText(); }
            internal bool TeamRoomOpen() { return owner.TeamRoomOpen(); }
            internal void ToggleAllowMidRunJoin() { owner.ToggleAllowMidRunJoin(); }
            internal void ToggleFriendlyGoopDamageRule() { owner.ToggleFriendlyGoopDamageRule(); }
            internal void ChangeRulePreset(int direction) { owner.ChangeRulePreset(direction); }
            internal void ToggleLobbyDifficultyFlag(byte bit) { owner.ToggleLobbyDifficultyFlag(bit); }
            internal bool ApplyRuleDraft(RunDifficultyRules draft) { return owner.TryCommitHostLobbyDifficulty(draft, true); }
            internal int foyerLanIndex { get { return owner.foyerLanIndex; } }
            internal bool hosting { get { return owner.hosting; } }
            internal string ipField { get { return owner.ipField; } }
            internal bool IsClient { get { return owner.IsClient; } }
            internal byte lobbyRules { get { return owner.lobbyRules; } }
            internal dfTextureSprite menuDivider { get { return owner.menuDivider; } }
            internal dfLabel menuFieldTitle { get { return owner.menuFieldTitle; } }
            internal dfLabel menuGateCaption { get { return owner.menuGateCaption; } }
            internal dfLabel menuVisibilityTitle { get { return owner.menuVisibilityTitle; } }
            internal MainMenuFoyerController networkMainMenu { get { return owner.networkMainMenu; } }
            internal dfButton networkSteamCopyButton { get { return owner.networkSteamCopyButton; } }
            internal bool SteamHasLobby { get { return owner.SteamHasLobby; } }
            internal bool teamEntryCommitted { get { return owner.teamEntryCommitted; } }
            internal float teamLeaveConfirmUntil { get { return owner.teamLeaveConfirmUntil; } }
            internal bool UsesUdpTransport { get { return owner.UsesUdpTransport; } }
        }

        private bool SteamBoardActive() { return lobbyPanelState.Presentation.SteamBoardActive(new EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort(this)); }
        private void EnsureRuleCard() { lobbyPanelState.Presentation.EnsureRuleCard(new EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort(this)); }
        private void ShowRuleCard(bool show) { lobbyPanelState.Presentation.ShowRuleCard(new EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort(this), show); }
        private static string RuleHpPreview(EtgMultiplayer.RunDifficultyRules rules, int n) { return EtgMultiplayer.LobbyBoardPresentation.RuleHpPreview(rules, n); }
        private static string RuleBlankPreview(EtgMultiplayer.DifficultyPresetId preset) { return EtgMultiplayer.LobbyBoardPresentation.RuleBlankPreview(preset); }
        private void TickRuleCard() { lobbyPanelState.Presentation.TickRuleCard(new EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort(this)); }
        private void LayoutRuleCard(float w, float h, float s) { lobbyPanelState.Presentation.LayoutRuleCard(new EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort(this), w, h, s); }
        private void SetBossReviveValue(bool armor, int value) { lobbyPanelState.Presentation.SetBossReviveValue(new EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort(this), armor, value); }
        private void StepRule(int row, int direction) { lobbyPanelState.Presentation.StepRule(new EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort(this), row, direction); }
        private dfButton RuleDialogButton(string name, MouseEventHandler click) { return lobbyPanelState.Presentation.RuleDialogButton(new EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort(this), name, click); }
        private dfLabel RuleDialogLabel(string name) { return lobbyPanelState.Presentation.RuleDialogLabel(new EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort(this), name); }
        private void EnsureRuleDialog() { lobbyPanelState.Presentation.EnsureRuleDialog(new EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort(this)); }
        private void CloseRuleDialog(bool returnFocus) { lobbyPanelState.Presentation.CloseRuleDialog(new EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort(this), returnFocus); }
        private void LayoutRuleDialog(float w, float h, float s) { lobbyPanelState.Presentation.LayoutRuleDialog(new EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort(this), w, h, s); }
        private void EnsureSteamBoardControls() { lobbyPanelState.Presentation.EnsureSteamBoardControls(new EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort(this)); }
        private void EnsureMidRunJoinButton() { lobbyPanelState.Presentation.EnsureMidRunJoinButton(new EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort(this)); }
        private void HideSteamBoardControls() { lobbyPanelState.Presentation.HideSteamBoardControls(new EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort(this)); }
        private void TickSteamBoardPage() { lobbyPanelState.Presentation.TickSteamBoardPage(new EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort(this)); }
        private void LayoutSteamBoard(EtgMultiplayer.LobbyLayout page, float w, UnityEngine.Vector2 screen, float s) { lobbyPanelState.Presentation.LayoutSteamBoard(new EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort(this), page, w, screen, s); }
        private string SteamBoardFallbackText(EtgMultiplayer.LobbyBoardEntry[] entries) { return lobbyPanelState.Presentation.SteamBoardFallbackText(new EtgMultiplayer.EtgMultiplayerPlugin.LobbyBoardPort(this), entries); }
        private enum NetworkMenuView { Closed, Choose, Steam, SteamCreate, SteamBrowser, Join, Connecting }
        private readonly NetworkMenuJoinViewCore networkMenuJoinView = new NetworkMenuJoinViewCore();
        private readonly LobbyNavigation networkLobbyNavigation = new LobbyNavigation();
        private readonly LobbyNavigation foyerLobbyNavigation = new LobbyNavigation();
        private MainMenuFoyerController networkMainMenu { get { return networkMenuJoinView.MainMenu; } }
        private dfPanel networkMenu;
        private dfLabel networkMenuTitle, networkAddressLabel, networkMenuStatus;
        private dfButton networkHostButton, networkJoinButton, networkConnectButton, networkBackButton;
        private dfButton networkReconnectButton, networkContinueHostButton;
        private dfTextbox networkAddressInput;
        // R13（计划 16.2 第 1 条）：Steam 入口是**加**在 IP 入口旁边的，不是替换它。
        private dfButton networkSteamHostButton, networkSteamJoinButton, networkSteamButton;
        private dfButton networkSteamStartButton;
        private dfLabel networkSteamStatus;
        private dfButton networkSteamBrowseButton, networkSteamCreateButton;
        private dfButton networkSteamPublicButton, networkSteamFriendsButton;
        private NetworkAddressTextbox networkSteamRoomNameInput;
        private dfButton[] networkSteamRoomRows;
        // R13.2：Steam 页是一张**房间页**（状态 + 成员 + 邀请/加入/离开），成员列表单独一行；
        // 之前这一页只借了几行按钮，地址框与连接键留在原地和它们叠在一起（用户报的截图）。
        private dfLabel networkSteamMembers;
        // 复制房间号：Steam 房间号 19 位数字没法口述/手抄，一键进系统剪贴板。
        // 它是四格大厅的一颗 dfGUI 按钮（2026-09-19 起大厅整页原生控件）；
        // 剪贴板写不进时 ClipboardBridge 以 Win32 为准重试（Unity setter 静默不生效）。
        private dfButton networkSteamCopyButton { get { return networkMenuJoinView.CopyButton; } }
        private float steamBoardCopyFeedbackUntil;
        private sealed class MenuTailState
        {
            internal bool steamRoomPageOpen;
            internal Material networkInputMaterial;
            internal PauseMenuController configuredPauseMenu;
            internal float reopenNetworkMenuAt = -1f;
            internal int addressClipboardFrame = -1;
            internal char addressClipboardKind;
        }
        private readonly MenuTailState menuTailState = new MenuTailState();
        private bool steamJoining { get { return networkMenuJoinView.Joining; } }
        private bool browserCreatingRoom;
        private bool connectionFromBrowser { get { return networkMenuJoinView.FromBrowser; } }
        // Steam P2P 连接页的超时：打洞+握手+元数据校验比 IP 直连慢，20 秒后明说超时
        // （而不是像旧版那样永远显示"正在连接"）。
        private const float SteamJoinTimeoutSeconds = 20f;
        private NetworkMenuView networkMenuView;
        private readonly EtgMultiplayerJoinClockCore joinClock = new EtgMultiplayerJoinClockCore();
        private enum DirectJoinSource { Menu, Panel, CommandLine }
        private UdpConnectTarget pendingLookup;
        private DirectJoinSource lookupSource;
        private int networkMenuBackFrame = -1;
        private bool leavingSession;

        private void InstallNetworkMenuHooks(Harmony harmony)
        {
            foreach (string name in new string[] { "FixButtonPositions", "UpdateMainMenuText", "InitializeMainMenu" })
                harmony.Patch(AccessTools.Method(typeof(MainMenuFoyerController), name),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("NetworkMenuLayoutPostfix")));
            harmony.Patch(AccessTools.Method(typeof(MainMenuFoyerController), "SignInToPlatform"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("NetworkMenuSelectedPrefix")));
            harmony.Patch(AccessTools.Method(typeof(MainMenuFoyerController), "Update"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("NetworkMenuUpdatePrefix")));
            harmony.Patch(AccessTools.Method(typeof(MainMenuFoyerController), "DisableMainMenu"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("NetworkMenuDisabledPrefix")));
            harmony.Patch(AccessTools.Method(typeof(PauseMenuController), "Start"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("PauseMenuStartedPostfix")));
            harmony.Patch(AccessTools.Method(typeof(PauseMenuController), "DoExitToMainMenu"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("PauseRoomExitPrefix")));
            harmony.Patch(AccessTools.Method(typeof(PauseMenuController), "DoQuickRestart"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("PauseQuickRestartPrefix")));
            InstallResultRestartHooks(harmony);
            InstallPersonalGunSelectHooks(harmony);
            InstallPersonalPauseHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(SteamManager), "Awake"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "SteamManagerAwakePostfix"));
            LogBoth("Native multiplayer menu installed below New Game; pause leave hook installed.");
        }

        private static bool UiLanguageIsChinese()
        {
            return GameManager.Options == null
                || GameManager.Options.CurrentLanguage == StringTableManager.GungeonSupportedLanguages.CHINESE;
        }

        private static bool lastUiLanguageEn;
        private static bool uiLanguageInitialized;

        private static void SyncUiLanguageState()
        {
            bool wantEn = !UiLanguageIsChinese();
            if (!uiLanguageInitialized || wantEn != lastUiLanguageEn)
            {
                bool changed = uiLanguageInitialized && wantEn != lastUiLanguageEn;
                uiLanguageInitialized = true;
                lastUiLanguageEn = wantEn;
                AppDomain.CurrentDomain.SetData("ETGM_UI_EN", wantEn ? bool.TrueString : null);
                if (changed && Instance != null)
                {
                    Instance.keyConflictRescanClock.ResetForLanguageChange();
                    Instance.settlementViewCache.Invalidate();
                }
            }
        }

        private static string MenuText(string english, string chinese)
        {
            return AppDomain.CurrentDomain.GetData("ETGM_UI_EN") != null ? english : chinese;
        }

        // 用户要求（2026-09-24）：面板按游戏画面等比缩放即可——设计基准 1280×720，
        // 缩放因子就是 min(画面宽/基准宽, 画面高/基准高)，不做任何自定义阈值或特殊分支。
        private const float PanelDesignWidth = 1280f;
        private const float PanelDesignHeight = 720f;

        private static float PanelLayoutScale(Vector2 screen)
        {
            if (screen.x <= 0f || screen.y <= 0f) return 1f;
            return Mathf.Max(0.25f, Mathf.Min(screen.x / PanelDesignWidth, screen.y / PanelDesignHeight));
        }

        private bool reopenNetworkMenuAfterLeave { get { return sessionAdmission.ReopenNetworkMenuAfterLeave; } }

        // Wait for the native title scene before taking over its menu.
        private void TickReopenNetworkMenu()
        {
            if (!reopenNetworkMenuAfterLeave || !Foyer.DoMainMenu) return;
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            if (menu == null || GameManager.Instance == null || GameManager.Instance.IsLoadingLevel) return;
            if (Time.unscaledTime < menuTailState.reopenNetworkMenuAt) return;
            try
            {
                if (!(bool)AccessTools.Field(typeof(MainMenuFoyerController), "Initialized").GetValue(menu)
                    || menu.NewGameButton == null) return;
                dfGUIManager gui = menu.NewGameButton.GUIManager;
                if (gui == null || !gui.enabled || gui.RenderCamera == null || !gui.RenderCamera.enabled) return;
                bool revealed = (bool)AccessTools.Method(typeof(MainMenuFoyerController), "IsDioramaRevealed")
                    .Invoke(menu, new object[] { true });
                if (!revealed) return;
                OpenNativeNetworkMenu(menu);
                sessionAdmission.CompleteMenuReopen();
                menuTailState.reopenNetworkMenuAt = -1f;
                LogBoth("Returned to the multiplayer menu after leaving the session.");
            }
            catch (Exception e)
            {
                menuTailState.reopenNetworkMenuAt = Time.unscaledTime + 1f;
                LogBoth("Reopen multiplayer menu failed: " + e.Message);
            }
        }

        public static void PauseMenuStartedPostfix(PauseMenuController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __instance.ExitToMainMenuButton == null) return;
            plugin.menuTailState.configuredPauseMenu = __instance;
            plugin.TickPauseMenuLabel();
        }

        public static bool PauseRoomExitPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || (!plugin.sessionStarted && !plugin.HasManualPeer && !plugin.hosting))
                return true;
            plugin.LeaveMultiplayerToMainMenu();
            return false;
        }

        public static bool PauseQuickRestartPrefix(PauseMenuController __instance)
        {
            return PrepareMenuQuickRestart(__instance.QuickRestartButton);
        }

        private static dfButton FirstFontedPauseRow(PauseMenuController menu, dfButton fallback)
        {
            dfButton[] all = new dfButton[] { menu.ReturnToGameButton, menu.BestiaryButton,
                menu.OptionsButton, menu.QuickRestartButton, menu.ExitToMainMenuButton, menu.QuitGameButton };
            foreach (dfButton button in all)
                if (button != null && button.Font != null) return button;
            return fallback != null && fallback.Font != null ? fallback : null;
        }

        private void TickPauseMenuLabel()
        {
            if (menuTailState.configuredPauseMenu == null || menuTailState.configuredPauseMenu.ExitToMainMenuButton == null) return;
            if (sessionStarted || HasManualPeer || hosting)
            {
                menuTailState.configuredPauseMenu.ExitToMainMenuButton.Text = hosting && !IsClient
                    ? MenuText("DISBAND ROOM", "解散房间")
                    : MenuText("LEAVE ROOM", "退出房间");
                menuTailState.configuredPauseMenu.ExitToMainMenuButton.Enable();
                // Native single-player Breach disables this entry and skips it in navigation.
                UIKeyControls keys = menuTailState.configuredPauseMenu.ExitToMainMenuButton.GetComponent<UIKeyControls>();
                if (keys != null)
                {
                    if (keys.up != null && keys.up.GetComponent<UIKeyControls>() != null)
                        keys.up.GetComponent<UIKeyControls>().down = menuTailState.configuredPauseMenu.ExitToMainMenuButton;
                    if (keys.down != null && keys.down.GetComponent<UIKeyControls>() != null)
                        keys.down.GetComponent<UIKeyControls>().up = menuTailState.configuredPauseMenu.ExitToMainMenuButton;
                }
            }
        }

        private void LeaveMultiplayerToMainMenu()
        {
            LeaveMultiplayerToMainMenuInternal(false);
        }

        private void LeaveMultiplayerToMainMenuInternal(bool skipRewardAckWait)
        {
            if (!skipRewardAckWait && hosting && !IsClient && DeferExitForRewardAcks(toFoyer: false)) return;
            if (leavingSession) return;
            leavingSession = true;
            bool deferredTeardown = false;
            try
            {
                if (!FlushRecoveryWrites(true, true))
                {
                    LogBoth("Cannot leave multiplayer before recovery writes complete; session retained.");
                    return;
                }
                sessionAdmission.RequestMenuReopenAfterLeave();
                LogBoth("Leaving multiplayer session by pause-menu request.");
                // V-1 遗留①：主动退出同样把全帧序列落盘（开关关闭时是空操作）。
                DumpFrameSeries();
                if (hosting && !IsClient)
                {
                    byte[] leave = BuildPacket(MsgLeaveSession, 0, Vector3.zero);
                    foreach (Peer peer in peers.Values)
                        if (peer.assignedSlot > 0 && peer.handle.IsValid)
                            for (int attempt = 0; attempt < NativeLeaveSendCount; attempt++)
                                SendTo(leave, peer.handle);
                }
                else if (IsClient && HasManualPeer)
                {
                    NotifyManualPeerOfLeave(BuildPacket(MsgLeaveSession, 0, Vector3.zero));
                    LogBoth("Pause-menu save-and-exit: MsgLeaveSession to host x"
                        + NativeLeaveSendCount + " (client leave path).");
                }
                bool clearRunMidGameSave = ShouldClearRunMidGameSave();
                bool useSteamFlushDelay = SteamHasLobby
                    || activeTransportKind == TransportKind.Steam
                    || activeTransportKind == TransportKind.Hybrid;
                if (useSteamFlushDelay && isActiveAndEnabled)
                {
                    sessionFloorFollow.SilenceNativeLeave();
                    if (steamSocketsTransport != null)
                        try { steamSocketsTransport.FlushFrame(); } catch { }
                    deferredTeardown = true;
                    StartCoroutine(FinishLeaveMultiplayerAfterFlushCR(clearRunMidGameSave));
                    return;
                }
                FinishLeaveMultiplayerTeardown(clearRunMidGameSave);
            }
            catch (Exception e) { LogBoth("Leave multiplayer cleanup failed: " + e); }
            finally { if (!deferredTeardown) leavingSession = false; }
        }

        private System.Collections.IEnumerator FinishLeaveMultiplayerAfterFlushCR(bool clearRunMidGameSave)
        {
            try
            {
                float until = Time.realtimeSinceStartup + 0.15f;
                while (Time.realtimeSinceStartup < until)
                {
                    if (steamSocketsTransport != null)
                        try { steamSocketsTransport.FlushFrame(); } catch { }
                    yield return null;
                }
                try
                {
                    FinishLeaveMultiplayerTeardown(clearRunMidGameSave);
                }
                catch (Exception e)
                {
                    LogBoth("Leave multiplayer cleanup failed: " + e);
                }
            }
            finally
            {
                sessionFloorFollow.ReleaseNativeLeave();
                leavingSession = false;
            }
        }

        private void FinishLeaveMultiplayerTeardown(bool clearRunMidGameSave)
        {
            RetireSessionForMainMenu(clearRunMidGameSave, hostInitiated: false);
            if (GameManager.HasInstance)
            {
                GameManager gm = GameManager.Instance;
                if (gm.IsPaused) gm.ForceUnpause();
                // LoadMainMenu lands on the native main menu (where the
                // multiplayer entry button lives) and sets
                // Foyer.DoMainMenu, so the reopen tick can show the
                // choose view right after.
                gm.LoadMainMenu();
            }
        }

        public static void NetworkMenuLayoutPostfix(MainMenuFoyerController __instance)
        {
            if (Instance != null) Instance.ConfigureNetworkMenuEntry(__instance);
        }

        private void ConfigureNetworkMenuEntry(MainMenuFoyerController menu)
        {
            if (menu == null || menu.XboxLiveButton == null || menu.NewGameButton == null) return;
            if (networkMainMenu != menu)
            {
                ClearNativeNetworkMenu();
                networkMenuJoinView.BindMainMenu(menu);
            }
            SyncUiLanguageState();
            dfButton entry = menu.XboxLiveButton;
            entry.Text = MenuText("MULTIPLAYER", "\u591a\u4eba\u8054\u673a");
            entry.IsEnabled = true;
            entry.IsVisible = networkMenuView == NetworkMenuView.Closed;
            Vector3 bottom = menu.QuitGameButton.RelativePosition;
            menu.NewGameButton.RelativePosition = new Vector3(bottom.x, bottom.y - 153f, bottom.z);
            entry.RelativePosition = new Vector3(bottom.x, bottom.y - 102f, bottom.z);
            menu.ControlsButton.RelativePosition = new Vector3(bottom.x, bottom.y - 51f, bottom.z);
            menu.ContinueGameButton.RelativePosition = new Vector3(bottom.x, bottom.y - 204f, bottom.z);
            List<dfControl> order = new List<dfControl>();
            if (menu.ContinueGameButton.IsEnabled) order.Add(menu.ContinueGameButton);
            order.Add(menu.NewGameButton);
            order.Add(entry);
            order.Add(menu.ControlsButton);
            order.Add(menu.QuitGameButton);
            SetMenuNavigation(order);
        }

        internal static void SetMenuNavigation(List<dfControl> controls)
        {
            for (int i = 0; i < controls.Count; i++)
            {
                UIKeyControls keys = controls[i].GetComponent<UIKeyControls>();
                if (keys == null) keys = controls[i].gameObject.AddComponent<UIKeyControls>();
                keys.up = controls[(i + controls.Count - 1) % controls.Count];
                keys.down = controls[(i + 1) % controls.Count];
                keys.left = keys.right = null;
                keys.selectOnAction = controls[i] is dfButton;
                controls[i].TabIndex = i;
            }
        }

        public static bool NetworkMenuSelectedPrefix(MainMenuFoyerController __instance)
        {
            if (Instance == null) return true;
            if (!Foyer.DoMainMenu || GameManager.Instance.IsLoadingLevel
                || (bool)AccessTools.Field(typeof(MainMenuFoyerController), "m_faded").GetValue(__instance)
                || (bool)AccessTools.Field(typeof(MainMenuFoyerController), "m_wasFadedThisFrame").GetValue(__instance))
                return false;
            bool revealed = (bool)AccessTools.Method(typeof(MainMenuFoyerController), "IsDioramaRevealed")
                .Invoke(__instance, new object[] { true });
            if (revealed) Instance.OpenNativeNetworkMenu(__instance);
            return false;
        }

        private void OpenNativeNetworkMenu(MainMenuFoyerController menu)
        {
            ConfigureNetworkMenuEntry(menu);
            if (networkMenu == null) CreateNativeNetworkMenu(menu);
            SetNativeMenuButtonsVisible(false);
            networkMenu.IsVisible = true;
            if (!dfGUIManager.ModalStackContainsControl(networkMenu)) dfGUIManager.PushModal(networkMenu);
            coopRecoveryInteraction.CloseNetworkPanel();
            // Probe before rendering Choose; a null lobby means "not checked", not unavailable.
            InstallSteamBridge();
            SetNetworkMenuView(NetworkMenuView.SteamBrowser);
        }

        private dfButton CreateNetworkMenuButton(string name, MouseEventHandler action)
        {
            dfButton source = networkMainMenu.NewGameButton;
            dfButton button = networkMenu.AddControl<LobbyMenuButton>();
            button.name = name;
            button.Font = source.Font;
            button.Atlas = source.Atlas;
            button.TextScale = ApplyNetworkMenuTextScale(source.TextScale);
            button.TextScaleMode = source.TextScaleMode;
            button.TextColor = source.TextColor;
            button.FocusTextColor = source.FocusTextColor;
            button.HoverTextColor = source.HoverTextColor;
            button.PressedTextColor = source.PressedTextColor;
            button.DisabledTextColor = source.DisabledTextColor;
            button.Shadow = source.Shadow;
            button.ShadowColor = source.ShadowColor;
            button.ShadowOffset = source.ShadowOffset;
            button.Padding = new RectOffset(source.Padding.left, source.Padding.right,
                source.Padding.top, source.Padding.bottom);
            button.Pivot = dfPivotPoint.TopLeft;
            button.AutoSize = false;
            button.TextAlignment = TextAlignment.Left;
            button.VerticalAlignment = dfVerticalAlignment.Middle;
            button.IsInteractive = true;
            button.CanFocus = true;
            button.Click += action;
            button.GotFocus += delegate
            {
                AkSoundEngine.PostEvent("Play_UI_menu_select_01", networkMainMenu.gameObject);
            };
            return button;
        }

        // 菜单字号基准集中在这一个函数里（守卫 tests/test_foyer_lobby.ps1 检查它存在）：
        // 面板的行位与控件高度按画面等比缩放，但**字号不跟着缩**——缩小字号会把中文压成一团
        // 糊字（实机截图验证过）。新增标签/按钮一律经这里取基准，别再手写数字。
        private static float ApplyNetworkMenuTextScale(float baseScale)
        {
            return baseScale;
        }

        private dfLabel CreateNetworkMenuLabel(string name)
        {
            dfButton source = networkMainMenu.NewGameButton;
            dfLabel label = networkMenu.AddControl<dfLabel>();
            label.name = name;
            LabelFont.Apply(label, source.Font);
            label.TextScale = ApplyNetworkMenuTextScale(source.TextScale * 0.65f);
            label.AutoSize = false;
            label.WordWrap = true;
            label.ProcessMarkup = false;
            label.Color = source.TextColor;
            label.Shadow = source.Shadow;
            label.ShadowColor = source.ShadowColor;
            label.ShadowOffset = source.ShadowOffset;
            label.IsInteractive = false;
            label.Pivot = dfPivotPoint.TopLeft;
            return label;
        }

        private void CreateNativeNetworkMenu(MainMenuFoyerController menu)
        {
            networkMenu = menu.NewGameButton.GUIManager.AddControl<dfPanel>();
            networkMenu.name = "EtgmMultiplayerMenu";
            networkMenu.BackgroundSprite = "";
            networkMenu.Pivot = dfPivotPoint.TopLeft;
            networkMenu.ClipChildren = false;
            networkMenuTitle = CreateNetworkMenuLabel("EtgmMenuTitle");
            networkHostButton = CreateNetworkMenuButton("EtgmHost", delegate { BeginMenuHosting(); });
            networkJoinButton = CreateNetworkMenuButton("EtgmJoin",
                delegate { SetNetworkMenuView(NetworkMenuView.Join); });
            networkReconnectButton = CreateNetworkMenuButton("EtgmRejoin", delegate
            {
                if (availableClientJournal == null) return;
                SetNetworkMenuView(NetworkMenuView.Join);
                networkAddressInput.Text = availableClientJournal.address;
                BeginMenuJoining();
            });
            // 房间内复用为邀请好友或切换局域网地址。
            networkSteamHostButton = CreateNetworkMenuButton("EtgmSteamHost", delegate
            {
                if (networkMenuView != NetworkMenuView.Steam) return;
                if (TeamRoomOpen())
                {
                    // 房间已开：这一行就是"邀请好友"。提示走同一个覆盖层/状态行实现，
                    // 免得菜单里说"已打开面板"而游戏里什么也没显示。
                    if (SteamHasLobby) SteamInviteFromGame();
                    else
                    {
                        ScanFoyerLanAddresses();
                        foyerLobbySelection.TryCycleLanAddress(foyerLanAddresses.Count);
                    }
                    return;
                }
                steamDirectoryVisibility.SelectRoomVisibility(SteamRoomVisibility.Unselected);
                browserCreatingRoom = false;
                SetNetworkMenuView(NetworkMenuView.SteamCreate);
            });
            networkSteamJoinButton = CreateNetworkMenuButton("EtgmSteamJoin", delegate
            {
                if (networkMenuView != NetworkMenuView.Steam) return;
                // 房间已经开着时，这一行是"离开房间"；没开时才是"加入房间"
                // （房间号填在加入页的地址框里——一个框，两种方案，计划 16.2 第 1 条）。
                if (TeamRoomOpen())
                {
                    LeaveTeamRoom();
                    return;
                }
                SetNetworkMenuView(NetworkMenuView.Join);
            });
            networkSteamBrowseButton = CreateNetworkMenuButton("EtgmSteamBrowse",
                delegate
                {
                    if (networkMenuView == NetworkMenuView.Steam)
                    {
                        directoryFriends = false;
                        SetNetworkMenuView(NetworkMenuView.SteamBrowser);
                    }
                    else if (networkMenuView == NetworkMenuView.SteamBrowser)
                        RequestSteamDirectory(true);
                });
            networkSteamStatus = CreateNetworkMenuLabel("EtgmSteamStatus");
            networkSteamMembers = CreateNetworkMenuLabel("EtgmSteamMembers");
            networkSteamRoomNameInput = networkMenu.AddControl<NetworkAddressTextbox>();
            networkSteamRoomNameInput.name = "EtgmSteamRoomName";
            networkSteamRoomNameInput.Font = menu.NewGameButton.Font;
            networkSteamRoomNameInput.TextScale = ApplyNetworkMenuTextScale(menu.NewGameButton.TextScale * 0.7f);
            // 输入框配色（深底 / 奶白字 / 亮黄铜光标 / 黄铜选区）集中在 LobbyInputStyle，与大厅同一套主题令牌。
            LobbyInputStyle(networkSteamRoomNameInput);
            networkSteamRoomNameInput.Pivot = dfPivotPoint.TopLeft;
            networkSteamRoomNameInput.Padding = new RectOffset(12, 12, 9, 6);
            networkSteamRoomNameInput.MaxLength = 64;
            networkSteamRoomNameInput.SelectOnFocus = true;
            networkSteamRoomNameInput.Text = MenuText("My Room", "我的联机房间");
            networkSteamRoomNameInput.IsInteractive = true;
            networkSteamRoomNameInput.CanFocus = true;
            networkSteamRoomNameInput.BackgroundSprite = networkSteamRoomNameInput.SelectionSprite = "input-fill";
            networkSteamPublicButton = CreateNetworkMenuButton("EtgmSteamPublic",
                delegate
                {
                    if (networkMenuView == NetworkMenuView.SteamBrowser || networkMenuView == NetworkMenuView.Choose)
                    {
                        directoryFriends = false;
                        browserControls.DirectoryChanged();
                        SetNetworkMenuView(NetworkMenuView.SteamBrowser);
                        RequestSteamDirectory(true);
                    }
                    else if (steamRoomVisibility == SteamRoomVisibility.Public) return;
                    else if (networkMenuView == NetworkMenuView.Steam && SteamBoardActive())
                    {
                        if (!ChangeSteamVisibility(SteamRoomVisibility.Public))
                            SetSteamNotice(string.IsNullOrEmpty(steamError)
                                ? MenuText("Visibility cannot change right now.", "当前不可修改可见性。") : steamError, 8f);
                        else RefreshSteamRoomPage();
                    }
                    else
                    {
                        steamDirectoryVisibility.SelectRoomVisibility(SteamRoomVisibility.Public);
                        SetNetworkMenuView(NetworkMenuView.SteamCreate);
                    }
                });
            networkSteamFriendsButton = CreateNetworkMenuButton("EtgmSteamFriends",
                delegate
                {
                    if (networkMenuView == NetworkMenuView.SteamBrowser || networkMenuView == NetworkMenuView.Choose)
                    {
                        directoryFriends = true;
                        browserControls.DirectoryChanged();
                        SetNetworkMenuView(NetworkMenuView.SteamBrowser);
                        RequestSteamDirectory(true);
                    }
                    else if (steamRoomVisibility == SteamRoomVisibility.Friends) return;
                    else if (networkMenuView == NetworkMenuView.Steam && SteamBoardActive())
                    {
                        if (!ChangeSteamVisibility(SteamRoomVisibility.Friends))
                            SetSteamNotice(string.IsNullOrEmpty(steamError)
                                ? MenuText("Visibility cannot change right now.", "当前不可修改可见性。") : steamError, 8f);
                        else RefreshSteamRoomPage();
                    }
                    else
                    {
                        steamDirectoryVisibility.SelectRoomVisibility(SteamRoomVisibility.Friends);
                        SetNetworkMenuView(NetworkMenuView.SteamCreate);
                    }
                });
            networkSteamCreateButton = CreateNetworkMenuButton("EtgmSteamCreate", delegate
            {
                if (networkMenuView == NetworkMenuView.SteamBrowser || networkMenuView == NetworkMenuView.Choose)
                {
                    steamDirectoryVisibility.SelectRoomVisibility(SteamRoomVisibility.Unselected);
                    browserCreatingRoom = networkMenuView == NetworkMenuView.SteamBrowser;
                    SetNetworkMenuView(NetworkMenuView.SteamCreate);
                    return;
                }
                if (networkMenuView != NetworkMenuView.SteamCreate) return;
                // 设计 §2.2：创建进行中不重复提交，按钮变"取消创建"；取消后迟到的成功
                // 回调走 stale-lobby-created 释放它自己的房间，不会留下半成品。
                if (steamLobby != null && steamLobby.Phase == SteamLobbyPhase.CreatingLobby)
                {
                    LeaveSteamLobby("create-cancel");
                    networkSteamStatus.Text = MenuText("Create cancelled.", "已取消创建。");
                    return;
                }
                if (steamLobby != null && steamLobby.Phase != SteamLobbyPhase.Idle
                    && steamLobby.Phase != SteamLobbyPhase.Unavailable)
                {
                    networkSteamStatus.Text = MenuText("Please wait for the current Steam request.",
                        "请等待当前 Steam 请求结束。");
                    return;
                }
                if (!BeginSteamHostLobby(networkSteamRoomNameInput.Text, steamRoomVisibility))
                {
                    networkSteamStatus.Text = string.IsNullOrEmpty(steamError)
                        ? MenuText("Steam room could not be created.", "Steam 房间创建失败。") : steamError;
                }
                // Remain on the form while the asynchronous operation is pending.
                // Its Back action cancels the operation; the success callback opens the room.
            });
            networkSteamRoomRows = new dfButton[5];
            for (int row = 0; row < networkSteamRoomRows.Length; row++)
            {
                int captured = row;
                networkSteamRoomRows[row] = CreateNetworkMenuButton("EtgmSteamRoom" + row,
                    delegate
                    {
                        if (networkMenuView == NetworkMenuView.SteamBrowser) SelectBrowserRow(captured);
                    });
            }
            // 房间开着时的“复制房间号”住在四格大厅（dfGUI 按钮 networkSteamCopyButton），
            // 状态行在无房间态显示 Steam 可用性/阶段。
            // R13.4：房间页的第三行——房主按它才真正开局（先建房、先邀请，再开始）。
            networkSteamStartButton = CreateNetworkMenuButton("EtgmSteamStart", delegate
            {
                if (networkMenuView != NetworkMenuView.Steam) return;
                if (!(SteamHasLobby ? StartSteamHostFromRoom() : StartTeamCharacterSelection()))
                    SetSteamNotice(MenuText("Cannot start yet; waiting for team connections.",
                        "暂时无法开始，正在等待队伍连接完成。"), 8f);
            });
            // Choose 页多一行"Steam 联机"：IP 两项与它各自独立，Steam 不可用时这一行明说不可用，
            // 但**不会**把 IP 入口一起禁掉（计划 16.2 第 1 条）。
            networkSteamButton = CreateNetworkMenuButton("EtgmSteam",
                delegate { SetNetworkMenuView(NetworkMenuView.Steam); });
            networkContinueHostButton = CreateNetworkMenuButton("EtgmContinueHost", delegate
            {
                if (networkMenuView != NetworkMenuView.Choose) return;
                if (BeginHostContinuation()) EnterFoyerFromNetworkMenu();
                else networkMenuStatus.Text = string.IsNullOrEmpty(hostCheckpointError)
                    ? MenuText("HOST CHECKPOINT UNAVAILABLE", "\u4e3b\u673a\u68c0\u67e5\u70b9\u65e0\u6cd5\u6062\u590d")
                    : hostCheckpointError;
            });
            networkAddressLabel = CreateNetworkMenuLabel("EtgmAddressLabel");
            networkAddressInput = networkMenu.AddControl<NetworkAddressTextbox>();
            networkAddressInput.name = "EtgmHostAddress";
            networkAddressInput.Font = menu.NewGameButton.Font;
            dfAtlas inputAtlas = networkMenu.gameObject.AddComponent<dfAtlas>();
            menuTailState.networkInputMaterial = new Material(menu.NewGameButton.Atlas.Material);
            menuTailState.networkInputMaterial.mainTexture = Texture2D.whiteTexture;
            inputAtlas.Material = menuTailState.networkInputMaterial;
            inputAtlas.AddItem(new dfAtlas.ItemInfo {
                name = "input-fill", region = new Rect(0f, 0f, 1f, 1f), sizeInPixels = Vector2.one });
            networkAddressInput.Atlas = inputAtlas;
            networkAddressInput.TextScale = ApplyNetworkMenuTextScale(menu.NewGameButton.TextScale * 0.7f);
            LobbyInputStyle(networkAddressInput);
            networkAddressInput.Pivot = dfPivotPoint.TopLeft;
            networkAddressInput.Padding = new RectOffset(12, 12, 9, 6);
            networkAddressInput.MaxLength = LobbyPanelInputSessionCore.PanelAddressLimit;
            networkAddressInput.SelectOnFocus = true;
            networkAddressInput.Text = ipField;
            networkAddressInput.IsInteractive = true;
            networkAddressInput.CanFocus = true;
            networkAddressInput.BackgroundSprite = networkAddressInput.SelectionSprite = "input-fill";
            networkSteamRoomNameInput.Atlas = inputAtlas;
            EnsureBrowserControls();
            networkAddressInput.TextSubmitted += delegate { BeginMenuJoining(); };
            networkAddressInput.TextCancelled += delegate { BackFromNetworkMenu(); };
            networkMenuStatus = CreateNetworkMenuLabel("EtgmConnectionStatus");
            networkConnectButton = CreateNetworkMenuButton("EtgmConnect", delegate { BeginMenuJoining(); });
            networkBackButton = CreateNetworkMenuButton("EtgmBack", delegate { BackFromNetworkMenu(); });
            // 四格大厅的格子控件（素材条带 + 盖字底 + 名字标签）懒建一次，房间页专用。
            EnsureSteamBoardControls();
            networkMenu.IsVisible = false;
        }

        // ---- 加入输入框的剪贴板快捷键（Ctrl+A/C/X/V）--------------------------
        // 三条入口共用一个执行体：OnKeyDown 组合键（夹具合成按键）、OnKeyPress 控制字符
        // （真实游戏唯一通路）、TickNativeNetworkMenu 的轮询兜底（个别环境 inputString
        // 不带控制字符）。同一帧可能两条入口触发同一个键，按“帧+键”去重（不同键同帧
        // 都放行——夹具就靠连续合成 Ctrl+A 再 Ctrl+V）。
        internal bool AddressClipboardShortcut(NetworkAddressTextbox box, char kind)
        {
            if (kind != '\x16' && kind != '\x01' && kind != '\x03' && kind != '\x18') return false;
            if (Time.frameCount == menuTailState.addressClipboardFrame && kind == menuTailState.addressClipboardKind) return true;
            if (box == null || box.ReadOnly) return false;
            switch (kind)
            {
                case '\x16': // Ctrl+V：Win32 直读 + 清洗（换行/控制字符会顶乱输入框）
                    {
                        string paste = ClipboardText.Clean(ClipboardBridge.GetText(),
                            box == networkAddressInput ? box.MaxLength : ClipboardText.MaxPasteLength);
                        if (string.IsNullOrEmpty(paste)) return false;
                        box.PasteAtCursor(paste);
                        break;
                    }
                case '\x01': // Ctrl+A 全选
                    box.SelectAll();
                    break;
                case '\x03': // Ctrl+C：有选择复制选择，没选择复制全文
                    {
                        string selected = box.SelectionLength > 0 ? box.SelectedTextWithSurrogatePairs() : null;
                        string copy = string.IsNullOrEmpty(selected) ? box.Text : selected;
                        if (string.IsNullOrEmpty(copy)) return false;
                        if (!ClipboardBridge.SetText(copy)) return false;
                        break;
                    }
                case '\x18': // Ctrl+X：剪切选择；没有选择时不吞键
                    {
                        if (box.SelectionLength <= 0) return false;
                        if (!ClipboardBridge.SetText(box.SelectedTextWithSurrogatePairs())) return false;
                        box.PasteAtCursor("");
                        break;
                    }
                default:
                    return false;
            }
            menuTailState.addressClipboardFrame = Time.frameCount;
            menuTailState.addressClipboardKind = kind;
            return true;
        }

        // 轮询兜底：只在加入页且地址框持有焦点时生效。
        private void TickAddressClipboardShortcuts()
        {
            if (networkMenuView == NetworkMenuView.Closed) return;
            NetworkAddressTextbox box = dfGUIManager.ActiveControl as NetworkAddressTextbox;
            if (box == null || !box.IsVisible || !box.IsEnabled || box.ReadOnly
                || networkMenu == null || !box.transform.IsChildOf(networkMenu.transform)) return;
            if (!Input.GetKey(KeyCode.LeftControl) && !Input.GetKey(KeyCode.RightControl)) return;
            if (Input.GetKeyDown(KeyCode.V)) AddressClipboardShortcut(box, '\x16');
            else if (Input.GetKeyDown(KeyCode.A)) AddressClipboardShortcut(box, '\x01');
            else if (Input.GetKeyDown(KeyCode.C)) AddressClipboardShortcut(box, '\x03');
            else if (Input.GetKeyDown(KeyCode.X)) AddressClipboardShortcut(box, '\x18');
        }

        private void LayoutNativeNetworkMenu()
        {
            SyncUiLanguageState();
            LayoutMenuPresentation();
        }

        private void SetNetworkMenuView(NetworkMenuView view)
        {
            if (networkMenuView == NetworkMenuView.SteamBrowser && view != NetworkMenuView.SteamBrowser)
                CancelSteamDirectory();
            networkMenuView = view;
            bool choose = view == NetworkMenuView.Choose;
            bool steam = view == NetworkMenuView.Steam;
            bool steamCreate = view == NetworkMenuView.SteamCreate;
            bool steamBrowser = view == NetworkMenuView.SteamBrowser;
            if ((steamBrowser || choose) && networkSteamCreateButton != null)
                networkSteamCreateButton.IsEnabled = true;
            SetBrowserControlsVisible(steamBrowser);
            bool connecting = view == NetworkMenuView.Connecting;
            // 加入页/连接页共用地址框那套控件；Steam 页是独立的房间页，两者不许同屏。
            bool addressView = view == NetworkMenuView.Join || connecting;
            bool roomOpen = TeamRoomOpen();
            networkReconnectButton.Text = MenuText("REJOIN LAST RUN (SLOT ", "重新加入上一局（槽 ")
                + SaveManager.CurrentSaveSlot + MenuText(")", "）");
            networkContinueHostButton.Text = MenuText("CONTINUE LAST RUN (SLOT ", "继续上一局（槽 ")
                + SaveManager.CurrentSaveSlot + MenuText(")", "）");
            // 标签别再写 Ctrl+V 提示（太长会被 logo 压住，用户截图），提示移到下方状态行。
            networkAddressLabel.Text = MenuText("LOBBY ID OR IP / HOST[:PORT]", "Steam 房间号或 IP / 域名[:端口]");
            if (steam && !roomOpen)
            {
                networkSteamHostButton.IsEnabled = networkSteamJoinButton.IsEnabled = true;
                networkSteamHostButton.Text = MenuText("CREATE ROOM", "创建房间");
                networkSteamJoinButton.Text = MenuText("ID / ADDRESS", "房间号 / 地址加入");
            }
            networkSteamBrowseButton.Text = steamBrowser
                ? MenuText("REFRESH", "刷新")
                : MenuText("BROWSE PUBLIC ROOMS", "浏览公开房间");
            if (steamBrowser) networkSteamCreateButton.Text = MenuText("CREATE ROOM", "创建房间");
            bool board = steam && roomOpen;
            networkSteamStartButton.IsVisible = board;
            RefreshSteamEntryButton();
            networkConnectButton.Text = MenuText("CONNECT", "\u8fde\u63a5");
            networkMenuStatus.Text = choose && availableClientJournal == null && !string.IsNullOrEmpty(recoveryError)
                ? recoveryError : "";
            networkHostButton.IsVisible = networkJoinButton.IsVisible = choose;
            networkSteamHostButton.IsVisible = networkSteamJoinButton.IsVisible = steam;
            networkSteamBrowseButton.IsVisible = (steam && !board) || steamBrowser;
            networkSteamCreateButton.IsVisible = steamCreate || steamBrowser;
            networkSteamPublicButton.IsVisible = networkSteamFriendsButton.IsVisible =
                steamCreate || steamBrowser || choose || (board && SteamHasLobby);
            networkSteamRoomNameInput.IsVisible = steamCreate;
            if (steamCreate && string.IsNullOrEmpty(networkSteamRoomNameInput.Text))
                networkSteamRoomNameInput.Text = MenuText("My Room", "我的联机房间");
            if (networkSteamRoomRows != null)
                for (int i = 0; i < networkSteamRoomRows.Length; i++)
                    networkSteamRoomRows[i].IsVisible = steamBrowser;
            networkSteamButton.IsVisible = false;
            if (networkSteamCopyButton != null) networkSteamCopyButton.IsVisible = board;
            if (!board) HideSteamBoardControls();
            // 状态行：房间页（无论开没开房）与加入页都显示；房间开着时显示"房间号 + 人数"。
            networkSteamStatus.IsVisible = steam || steamCreate || steamBrowser || view == NetworkMenuView.Join;
            if (networkSteamStatus.IsVisible)
                networkSteamStatus.Text = board ? ""
                    : steamBrowser ? (directoryBusy ? MenuText("SEARCHING ROOMS...", "正在查询房间…")
                        : string.IsNullOrEmpty(directoryError) ? MenuText("SELECT A ROOM TO JOIN.", "选择一个房间加入。")
                        : directoryError)
                    : steamCreate ? (steamRoomVisibility == SteamRoomVisibility.Unselected
                        ? MenuText("Choose visibility before creating.", "创建前请选择房间可见性。") : "")
                    : SteamStatusText();
            // 连接/恢复状态行属于选择页与加入页；Steam 房间页有自己的一行，两者同屏就会叠字
            // （夹具的 `MenuControlsDoNotOverlap` 就是这么量出来的）。
            networkMenuStatus.IsVisible = !steam && !steamCreate && !steamBrowser;
            if (view == NetworkMenuView.Join)
                networkMenuStatus.Text = "";
            networkSteamMembers.IsVisible = false;
            networkSteamMembers.Text = "";
            networkReconnectButton.IsVisible = choose && availableClientJournal != null;
            networkContinueHostButton.IsVisible = choose && availableHostCheckpoint != null;
            if (networkContinueHostButton.IsVisible)
                networkMenuStatus.Text = MenuText("Slot ", "存档槽 ") + SaveManager.CurrentSaveSlot + " · "
                    + MenuText("FLOOR CHECKPOINT ", "\u5173\u5361\u8d77\u70b9\u68c0\u67e5\u70b9 ")
                    + availableHostCheckpoint.floor.generation;
            else if (choose && !networkReconnectButton.IsVisible && !string.IsNullOrEmpty(hostCheckpointError))
                networkMenuStatus.Text = hostCheckpointError;
            else if (choose && networkReconnectButton.IsVisible)
                networkMenuStatus.Text = MenuText("Slot ", "存档槽 ") + SaveManager.CurrentSaveSlot
                    + MenuText(" · Rejoin your last run.", " · 重新加入本人上一局。");
            else if (choose && !networkReconnectButton.IsVisible && string.IsNullOrEmpty(networkMenuStatus.Text))
                networkMenuStatus.Text = MenuText("Save slot ", "当前存档槽 ") + SaveManager.CurrentSaveSlot
                    + MenuText(" has no multiplayer checkpoint; saves from other slots are kept separate.",
                        " 没有可继续的联机记录；其他槽的记录不会代入。");
            // 地址标签/地址框/连接键**只属于**加入页与连接页。Steam 房间页把它们全部隐藏——
            // 不是"留在原地不管"，那正是用户截图里"地址框压在房间按钮上"的来源。
            networkAddressLabel.IsVisible = networkAddressInput.IsVisible = addressView;
            networkConnectButton.IsVisible = addressView;
            networkConnectButton.IsEnabled = !connecting;
            networkAddressInput.ReadOnly = connecting;
            networkAddressInput.IsInteractive = !connecting;
            menuTailState.steamRoomPageOpen = roomOpen;
            // 房间开着时整页是 dfGUI 四格大厅，键盘导航与鼠标点击都走游戏自己的 UI 栈；
            // 其余页面照旧走 dfGUI 焦点链。
            List<dfControl> controls = choose
                ? new List<dfControl> { networkHostButton, networkJoinButton, networkBackButton }
                : board
                    ? new List<dfControl> { networkSteamPublicButton, networkSteamFriendsButton,
                        networkSteamCopyButton, networkSteamHostButton,
                        networkSteamStartButton, networkSteamJoinButton,
                        networkSteamBrowseButton, networkBackButton }
                : steamCreate
                    ? new List<dfControl> { networkSteamRoomNameInput, networkSteamPublicButton,
                        networkSteamFriendsButton, networkSteamCreateButton, networkBackButton }
                : steamBrowser
                    ? new List<dfControl> { networkSteamPublicButton, networkSteamFriendsButton,
                        browserControls.Search, browserControls.Joinable, browserControls.Compatible,
                        browserControls.Distance,
                        networkSteamRoomRows[0], networkSteamRoomRows[1], networkSteamRoomRows[2],
                        networkSteamRoomRows[3], networkSteamRoomRows[4], browserControls.Previous, browserControls.Next,
                        networkSteamBrowseButton, browserControls.Mods, browserJoin, networkSteamCreateButton, networkBackButton }
                : steam
                    ? new List<dfControl> { networkSteamHostButton, networkSteamJoinButton,
                        networkSteamBrowseButton, networkBackButton }
                : connecting ? new List<dfControl> { networkBackButton }
                : new List<dfControl> { networkAddressInput, networkConnectButton, networkBackButton };
            if (choose && networkReconnectButton.IsVisible) controls.Insert(2, networkReconnectButton);
            if (choose && networkContinueHostButton.IsVisible) controls.Insert(2, networkContinueHostButton);
            TickSteamBoardPage();
            LayoutNativeNetworkMenu();
            if (board)
            {
                if (networkMidRunJoinButton != null && networkMidRunJoinButton.IsVisible)
                    controls.Insert(2, networkMidRunJoinButton);
                if (networkFriendlyGoopButton != null && networkFriendlyGoopButton.IsVisible)
                {
                    int startIndex = controls.IndexOf(networkSteamStartButton);
                    if (startIndex >= 0) controls.Insert(startIndex, networkFriendlyGoopButton);
                    else controls.Add(networkFriendlyGoopButton);
                }
                lobbyPanelState.Presentation.AddMemberControls(controls);
                if (networkLanCopyButton != null && networkLanCopyButton.IsVisible)
                    controls.Insert(controls.IndexOf(networkSteamCopyButton) + 1, networkLanCopyButton);
                if (networkLanSwitchButton != null && networkLanSwitchButton.IsVisible)
                    controls.Add(networkLanSwitchButton);
            }
            else if ((steamCreate || choose) && networkMidRunJoinButton != null && networkMidRunJoinButton.IsVisible)
            {
                controls.Insert(Mathf.Min(3, controls.Count), networkMidRunJoinButton);
            }
            if (choose || steamBrowser)
            {
                controls.Remove(networkSteamPublicButton);
                controls.Remove(networkSteamFriendsButton);
                controls.Insert(0, lobbyChrome.IpTab);
                controls.Insert(0, networkSteamFriendsButton);
                controls.Insert(0, networkSteamPublicButton);
                if (steamBrowser) controls.Add(lobbyChrome.RoomIdButton);
            }
            networkLobbyNavigation.Reset(controls);
            networkLobbyNavigation.Refresh(networkMenu);
            if (controls.Count > 0)
            {
                if (choose) networkHostButton.Focus();
                else
                    foreach (dfControl control in controls)
                        if (control != null && control.IsVisible && control.IsEnabled
                            && control.CanFocus && control.IsInteractive) { control.Focus(); break; }
            }
            if (steamBrowser)
            {
                steamDirectoryVisibility.ShowDirectory();
                RequestSteamDirectory(false);
            }
            else steamDirectoryVisibility.HideDirectory();
        }

        // 主菜单 UI 相机只渲染自己那一层（实测 cullingMask 只含该层），而 AddControl 出来的
        // GameObject 默认落在 layer 0 ⇒ 相机看不到它们。对齐后 dfGUI 侧数据（渲染列表、几何、层、z）
        // 与原生控件完全一致。注意：主菜单路径下面板仍不进画面的根因尚未确定（非本轮改动引入），
        // 证据与已排除项见台账 F.239 与 docs/lobby-v1/公开房间大厅设计.md 同日期小节。
        private void MatchMenuLayer(dfControl control)
        {
            if (control == null || networkMainMenu == null || networkMainMenu.NewGameButton == null) return;
            int layer = networkMainMenu.NewGameButton.gameObject.layer;
            SetLayerRecursive(control, layer);
        }

        private static void SetLayerRecursive(dfControl control, int layer)
        {
            if (control == null) return;
            if (control.gameObject.layer != layer) control.gameObject.layer = layer;
            foreach (dfControl child in control.Controls) SetLayerRecursive(child, layer);
        }

        private void TickSteamBrowserPage()
        {
            if (networkMenuView != NetworkMenuView.SteamBrowser || networkSteamRoomRows == null) return;
            TickSteamDirectory();
        }

        // 创建页每帧刷新（设计 §2.2）：创建进行中按钮禁用重复提交、显示"创建中"并可取消，
        // 完成后按钮回到常规文案；失败保留用户已填内容与可读原因。
        private void TickSteamCreatePage()
        {
            if (networkMenuView != NetworkMenuView.SteamCreate || networkSteamCreateButton == null) return;
            bool creating = steamLobby != null && steamLobby.Phase == SteamLobbyPhase.CreatingLobby;
            if (creating)
                networkSteamStatus.Text = MenuText("CREATING ROOM...", "正在创建房间…");
            else if (steamLobby != null && !steamLobby.SteamEntryAvailable) networkSteamStatus.Text = SteamAvailabilityDetail();
            else if (!string.IsNullOrEmpty(steamError)) networkSteamStatus.Text = steamError;
            if (steamLobby != null && steamLobby.CurrentLobbyId.Length > 0
                && steamLobby.Phase == SteamLobbyPhase.LobbyReady)
                SetNetworkMenuView(NetworkMenuView.Steam);
        }

        // 房间页每一帧的轻量刷新：房间开/关会改变整页形态（创建/加入行 ↔ 四格大厅）。
        // 名单、复制反馈、开始按钮都住在 TickSteamBoardPage / LayoutSteamBoard，这里不再管。
        private void RefreshSteamRoomPage()
        {
            if (networkSteamMembers == null) return;
            bool open = TeamRoomOpen();
            if (open != menuTailState.steamRoomPageOpen && networkMenuView == NetworkMenuView.Steam)
            {
                SetNetworkMenuView(NetworkMenuView.Steam);
            }
        }

        // Fresh entry and pre-run retry have no old room to retire.
        private void ClearPeersAndEnemiesForEntry()
        {
            ClearPeerState();
            ClearEnemies();
        }

        private bool BeginClientConnection(UdpConnectTarget target)
        {
            if (listenFailed)
            {
                connectionState.SetLinkError(MenuText("UDP port unavailable.", "UDP \u7aef\u53e3\u4e0d\u53ef\u7528\u3002"));
                return false;
            }
            if (target == null)
            {
                connectionState.SetLinkError(MenuText("Enter an IPv4 address or hostname, optionally followed by :port (1-65535).", "请输入 IPv4 或域名，可附加 :端口（1–65535）。"));
                return false;
            }
            if (target.Endpoint == null)
            {
                connectionState.SetLinkError(MenuText("Could not resolve the host to IPv4.", "域名未能解析到 IPv4 地址。"));
                return false;
            }
            // R13.3：IP 入口开局 = 这一局用 UDP transport（句柄由 UDP adapter 分配），
            // 与 Steam 房间开局**互斥**：不允许中途换 transport。
            if (!UseUdpTransport())
            {
                connectionState.SetLinkError(udpTransport == null
                    ? MenuText("UDP port unavailable.", "UDP 端口不可用。")
                    : MenuText("Leave the current session before using LAN/IP.", "请先离开当前会话，再使用局域网/IP 连接。"));
                return false;
            }
            PeerHandle handle = udpTransport == null ? default(PeerHandle) : udpTransport.HandleFor(target.Endpoint);
            if (!handle.IsValid)
            {
                connectionState.SetLinkError(MenuText("UDP port unavailable.", "UDP \u7aef\u53e3\u4e0d\u53ef\u7528\u3002"));
                return false;
            }
            // Validate first. A reconnect keeps the run; only replacement leaves the
            // old binding, and it must finish before preparing the new recovery.
            if (ReconnectCurrentClient(handle)) return true;
            if (hosting || (HasManualPeer && !manualPeer.Equals(handle)))
                LeaveNetworkSession("replace-session", true);
            else
                ClearPeersAndEnemiesForEntry();
            PrepareClientRecovery(handle);
            sessionAuthority.PrepareJoin();
            sessionAdmission.RevokeTeamEntry();
            SetManualPeer(handle);
            connectionState.SetLinkWithError(LinkState.Connecting, "");
            connectionState.SetSinceLastRx(999f);
            runIdentityHello.RequestImmediateHello();
            lobbyPanelInput.SetAddress(target.Text);
            LogBoth("Connecting to " + ConnectionText(handle) + " over udp ...");
            return true;
        }

        private void BeginMenuJoining()
        {
            if (networkMenuView != NetworkMenuView.Join) return;
            networkMenuJoinView.ClearBrowserOrigin();
            string target = networkAddressInput.Text == null ? "" : networkAddressInput.Text.Trim();
            // R13（计划 16.2 第 1 条）：同一个地址框既收主机地址，也收 Steam 房间号。
            // 判据是纯函数 `SteamJoinTargets.Classify`（离线合同套件里逐条测过）。
            SteamJoinTarget targetKind = SteamJoinTargets.Classify(target);
            if (targetKind == SteamJoinTarget.SteamPeerAddress)
            {
                string resolvedLobby = null;
                ulong hostSteamId;
                if (SteamJoinTargets.TryExtractSteamPeerId(target, out hostSteamId))
                    TryResolveSteamPeerLobbyId(hostSteamId, out resolvedLobby);
                if (string.IsNullOrEmpty(resolvedLobby))
                {
                    networkMenuStatus.Text = MenuText(
                        "Saved run was hosted on Steam. Join via Steam invite, Friends list, or paste the Steam Lobby ID.",
                        "该恢复存档来自 Steam 房间，请通过 Steam 邀请、好友列表或粘贴 Steam 房间号重连。");
                    return;
                }
                target = resolvedLobby;
                targetKind = SteamJoinTarget.SteamLobbyId;
            }
            if (targetKind == SteamJoinTarget.SteamLobbyId)
            {
                if (!BeginSteamJoinLobby(target))
                {
                    // The separate Steam status on the join page already shows the repair instructions.
                    networkMenuStatus.Text = steamAvailabilityReason == SteamGameBridge.InstallFailure ? ""
                        : string.IsNullOrEmpty(steamError) ? MenuText("STEAM JOIN UNAVAILABLE", "Steam 加入不可用") : steamError;
                    return;
                }
                networkMenuJoinView.SteamJoinAccepted(target);
                joinClock.BeginAttempt(Time.unscaledTime);
                SetNetworkMenuView(NetworkMenuView.Connecting);
                return;
            }
            StartCoroutine(JoinDirect(UdpConnectTarget.Parse(target, cfgRemotePort.Value), DirectJoinSource.Menu));
        }

        private System.Collections.IEnumerator JoinDirect(UdpConnectTarget target, DirectJoinSource source)
        {
            bool fromMenu = source == DirectJoinSource.Menu;
            if (pendingLookup != null && lookupSource == source && target != null && pendingLookup.Text == target.Text) yield break;
            pendingLookup = null;
            if (target != null && target.Endpoint == null)
            {
                bool wasHosting = hosting;
                pendingLookup = target;
                lookupSource = source;
                if (fromMenu) networkMenuStatus.Text = MenuText("RESOLVING HOST...", "正在解析域名…");
                IAsyncResult lookup = target.BeginLookup();
                do
                {
                    yield return null;
                    if (pendingLookup != target) continue;
                    bool cancelled;
                    if (fromMenu)
                        cancelled = networkMenuView != NetworkMenuView.Join || networkAddressInput.Text.Trim() != target.Text;
                    else if (source == DirectJoinSource.Panel)
                        cancelled = !panelOpen || hosting != wasHosting || ipField.Trim() != target.Text;
                    else
                        cancelled = hosting || HasManualPeer || ipField.Trim() != target.Text;
                    if (cancelled)
                    {
                        pendingLookup = null;
                        if (fromMenu && networkMenuView == NetworkMenuView.Join) networkMenuStatus.Text = "";
                    }
                } while (!lookup.IsCompleted);
                target.FinishLookup(lookup);
                if (pendingLookup != target) yield break;
                pendingLookup = null;
            }
            if (!BeginClientConnection(target))
            {
                if (fromMenu) networkMenuStatus.Text = linkError;
                if (source == DirectJoinSource.CommandLine) Log.LogWarning("-etgm-connect: " + linkError);
                yield break;
            }
            if (!fromMenu) yield break;
            networkMenuJoinView.DirectJoinAccepted();
            joinClock.BeginAttempt(Time.unscaledTime);
            SetNetworkMenuView(NetworkMenuView.Connecting);
        }

        private void BeginMenuHosting()
        {
            if (networkMenuView != NetworkMenuView.Choose) return;
            BeginUnifiedHostSession("native-menu-unified");
        }

        private void BeginUnifiedHostSession(string source)
        {
            if (steamLobby == null) InstallSteamBridge();
            if (steamLobby != null && steamLobby.SteamEntryAvailable
                && steamLobby.Phase == SteamLobbyPhase.Idle
                && !string.IsNullOrEmpty(OwnSteamId())
                && LocalContentFingerprint() != 0)
            {
                string roomName = networkSteamRoomNameInput != null
                    && SteamRoomText.Clean(networkSteamRoomNameInput.Text, 64).Length > 0
                    ? networkSteamRoomNameInput.Text : MenuText("My Room", "我的联机房间");
                // 直连页和 F9 都没有可见性选项，不沿用创建页草稿或上个房间的公开设置。
                if (BeginSteamHostLobby(roomName, SteamRoomVisibility.Friends))
                {
                    if (networkMenuStatus != null)
                        networkMenuStatus.Text = MenuText("Opening Steam + LAN room...", "正在创建 Steam + 局域网房间...");
                    return;
                }
            }
            StartHostSession(source + "-lan-fallback");
        }

        // IP 主机入口显式选定 UDP；Steam 房间由独立入口启动，source 只进日志。
        private void StartHostSession(string source)
        {
            if (listenFailed)
            {
                networkMenuStatus.Text = MenuText("UDP port unavailable.", "UDP 端口不可用。");
                return;
            }
            if (!UseUdpTransport())
            {
                connectionState.SetLinkError(udpTransport == null
                    ? MenuText("UDP port unavailable.", "UDP 端口不可用。")
                    : MenuText("Leave the current session before using LAN/IP.", "请先离开当前会话，再使用局域网/IP 连接。"));
                networkMenuStatus.Text = linkError;
                return;
            }
            ClearPeersAndEnemiesForEntry();
            ClearManualPeer();
            sessionAuthority.OpenHostLobby();
            connectionState.SetLinkWithError(LinkState.Listening, "");
            LogBoth("Host session OPENED (" + source + ") on " + TransportName(activeTransportKind)
                + " port " + boundPort + ".");
            ShowTeamRoom();
        }

        private void EnterFoyerFromNetworkMenu()
        {
            // 主菜单控制器是进入前厅的入口；从网络菜单进来时它已经被记录，但从好友邀请
            // 直接进房的那条路没有经过菜单，所以这里兜一次（拿不到就明确报错，不静默失败）。
            MainMenuFoyerController menu = networkMainMenu;
            if (menu == null) menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            if (menu == null)
            {
                LogBoth("Cannot enter the foyer: the main menu controller was not found.");
                return;
            }
            networkMenuJoinView.BindMainMenu(menu);
            GameManager.Instance.CurrentGameType = GameManager.GameType.SINGLE_PLAYER;
            GameManager.Instance.InjectedFlowPath = null;
            AccessTools.Method(typeof(MainMenuFoyerController), "NewGameInternal").Invoke(menu, null);
        }

        // Cancelling a pending join releases only a pending/entered Steam lobby.
        // It must not clear room notices or load another scene.
        private void CancelPendingMenuJoin()
        {
            if (HasManualPeer)
                NotifyManualPeerOfLeave(BuildPacket(MsgLeaveSession, 0, Vector3.zero));
            ResetLocalSessionState();
            connectionState.ClearLinkError();
            if (steamJoining || (steamLobby != null && steamLobby.CurrentLobbyId.Length > 0))
                LeaveSteamLobby("menu-cancel");
            ClearPendingSteamJoin();
        }

        private void BackFromNetworkMenu()
        {
            if (networkMenuView == NetworkMenuView.Closed || networkMenuBackFrame == Time.frameCount) return;
            if (networkMenuView == NetworkMenuView.Choose && steamLobby != null
                && steamLobby.Phase == SteamLobbyPhase.CreatingLobby) return;
            networkMenuBackFrame = Time.frameCount;
            if (networkMenuView == NetworkMenuView.Steam && TeamRoomOpen())
            {
                LeaveTeamRoom();
                return;
            }
            if (networkMenuView == NetworkMenuView.Connecting)
            {
                CancelPendingMenuJoin();
                SetNetworkMenuView(connectionFromBrowser ? NetworkMenuView.SteamBrowser : NetworkMenuView.Join);
                networkMenuJoinView.ClearBrowserOrigin();
            }
            else if (networkMenuView == NetworkMenuView.Join) SetNetworkMenuView(NetworkMenuView.Choose);
            else if (networkMenuView == NetworkMenuView.SteamCreate)
            {
                if (steamLobby != null && steamLobby.Phase == SteamLobbyPhase.CreatingLobby)
                    LeaveSteamLobby("create-cancel");
                SetNetworkMenuView(browserCreatingRoom ? NetworkMenuView.SteamBrowser : NetworkMenuView.Steam);
            }
            else if (networkMenuView == NetworkMenuView.SteamBrowser)
                CloseNativeNetworkMenu(true);
            // Steam 页的"返回"必须真的回上一级（多人联机的入口选择页）。旧写法是 Steam → Steam，
            // 等于返回键/手柄 Cancel 在这一页原地不动：玩家进了 Steam 页就退不出菜单（实机夹具量出来的）。
            else if (networkMenuView == NetworkMenuView.Steam)
                SetNetworkMenuView(NetworkMenuView.Choose);
            else CloseNativeNetworkMenu(true);
        }

        private void SetNativeMenuButtonsVisible(bool visible)
        {
            if (networkMainMenu == null) return;
            foreach (dfButton button in new dfButton[] { networkMainMenu.NewGameButton,
                networkMainMenu.ControlsButton, networkMainMenu.XboxLiveButton, networkMainMenu.QuitGameButton,
                networkMainMenu.ContinueGameButton })
            {
                // Native visibility changes otherwise schedule New Game focus on the next frame.
                bool autoFocus = button.AutoFocus;
                button.AutoFocus = false;
                button.IsVisible = visible && button.IsEnabled;
                button.AutoFocus = autoFocus;
            }
        }

        private void CloseNativeNetworkMenu(bool restore)
        {
            CloseBrowserModsDialog(false);
            CancelSteamDirectory();
            if (networkMenu != null)
            {
                if (dfGUIManager.ModalStackContainsControl(networkMenu)) dfGUIManager.PopModalToControl(networkMenu, true);
                networkMenu.IsVisible = false;
            }
            networkMenuView = NetworkMenuView.Closed;
            if (restore && networkMainMenu != null)
            {
                SetNativeMenuButtonsVisible(true);
                ConfigureNetworkMenuEntry(networkMainMenu);
                networkMainMenu.XboxLiveButton.Focus();
            }
        }

        public static void NetworkMenuDisabledPrefix(MainMenuFoyerController __instance)
        {
            if (Instance != null && Instance.networkMainMenu == __instance) Instance.CloseNativeNetworkMenu(false);
        }

        public static bool NetworkMenuUpdatePrefix(MainMenuFoyerController __instance)
        {
            EtgMultiplayerPlugin mod = Instance;
            if (mod == null || mod.networkMainMenu != __instance || mod.networkMenuView == NetworkMenuView.Closed)
                return true;
            mod.TickNativeNetworkMenu();
            return mod.networkMenuView == NetworkMenuView.Closed;
        }

        private void TickNativeNetworkMenu()
        {
            SyncUiLanguageState();
            if (!Foyer.DoMainMenu || GameManager.Instance.IsLoadingLevel)
            {
                CloseNativeNetworkMenu(false);
                return;
            }
            networkMainMenu.NewGameButton.GUIManager.UIScale = Pixelator.Instance.ScaleTileScale / 3f;
            RefreshSteamRoomPage();
            TickSteamBoardPage();
            TickSteamBrowserPage();
            TickSteamCreatePage();
            LayoutNativeNetworkMenu();
            networkLobbyNavigation.Refresh(networkMenu);
            TickAddressClipboardShortcuts();
            if (networkMenuView == NetworkMenuView.Steam && IsClient && clientTeamEntryGranted
                && mySlot > 0 && link == LinkState.Connected)
            {
                foyerLobbySelection.Collapse();
                EnterFoyerFromNetworkMenu();
                return;
            }
            if (TryConsumeNetworkPanelEscape()) return;
            if (Input.GetKeyDown(KeyCode.Escape) || (BraveInput.PlayerlessInstance != null
                && BraveInput.PlayerlessInstance.ActiveActions != null
                && BraveInput.PlayerlessInstance.ActiveActions.CancelAction.WasPressed))
            {
                if (IsBrowserModsDialogOpen)
                {
                    CloseBrowserModsDialog(true);
                    return;
                }
                BackFromNetworkMenu();
                return;
            }
            if (networkMenuView != NetworkMenuView.Connecting) return;
            if (steamJoining && !(mySlot > 0 && link == LinkState.Connected))
            {
                // Steam 加入的进度由 lobby 状态机报告；IP 那条链路的判据不适用于它。
                // 失败必须说清楚（2026-09-19 用户反馈"P2P 连接失败没有提示"）：
                // steamError（如 P2P connect fail）优先；状态机 Suspended 明说失败；
                // 一直没动静则按超时提示。返回键始终可以取消（会顺手离开房间）。
                joinClock.ResetConnectedAt();
                string steamLine;
                if (!string.IsNullOrEmpty(steamError))
                    steamLine = steamError;
                // Suspended 之后 bridge 会自动进入重连（Reconnecting），失败文案要覆盖两个状态：
                // 告诉玩家"失败了，正在自动重试"，返回键随时可以取消。
                else if (steamLobby != null && (steamLobby.Phase == SteamLobbyPhase.Suspended
                    || steamLobby.Phase == SteamLobbyPhase.Reconnecting))
                    steamLine = MenuText("STEAM P2P CONNECTION FAILED - RETRYING (BACK TO CANCEL)",
                        "Steam P2P 连接失败，正在重试（返回取消）");
                else if (Time.unscaledTime - joinClock.ConnectStarted > SteamJoinTimeoutSeconds)
                    steamLine = MenuText("STEAM P2P CONNECTION TIMED OUT - GO BACK AND RETRY",
                        "Steam P2P 连接超时，请返回重试");
                else
                    steamLine = SteamStatusText();
                networkMenuStatus.Text = steamLine;
                return;
            }
            if (mySlot > 0 && link == LinkState.Connected)
            {
                if (!clientTeamEntryGranted && !clientRecoveryRequired && !clientHostResumeRequired && !sessionStarted)
                {
                    ShowTeamRoom();
                    return;
                }
                if (clientHostResumeRequired && clientHostCheckpoint == null)
                {
                    joinClock.ResetConnectedAt();
                    networkMenuStatus.Text = MenuText("RECEIVING HOST CHECKPOINT",
                        "\u6b63\u5728\u63a5\u6536\u4e3b\u673a\u68c0\u67e5\u70b9");
                    return;
                }
                if (clientRecoveryRequired && !clientHostResumeRequired)
                {
                    TryMatchCrossTransportClientJournal();
                    string problem = null;
                    Guid host = ParticipantForSlot(0);
                    if (pendingClientJournal == null)
                    {
                        if (availableClientJournal != null && !availableClientJournal.ended
                            && (!sessionStarted || currentFloorDescriptor == null || host == Guid.Empty))
                            problem = MenuText("VERIFYING PREVIOUS RUN", "\u6b63\u5728\u6838\u5bf9\u4e0a\u4e00\u5c40");
                        else
                            problem = MenuText("MATCHING RECOVERY FILE REQUIRED",
                                "\u7f3a\u5c11\u672c\u5c40\u5bf9\u5e94\u7684\u6062\u590d\u5b58\u6863");
                    }
                    else if (pendingClientJournal.identity != participantId
                        || pendingClientJournal.slot != mySlot)
                        problem = MenuText("MATCHING RECOVERY FILE REQUIRED",
                            "\u7f3a\u5c11\u672c\u5c40\u5bf9\u5e94\u7684\u6062\u590d\u5b58\u6863");
                    else if (!sessionStarted || currentFloorDescriptor == null || host == Guid.Empty)
                        problem = MenuText("VERIFYING PREVIOUS RUN", "\u6b63\u5728\u6838\u5bf9\u4e0a\u4e00\u5c40");
                    else if (pendingClientJournal.host != host)
                        problem = MenuText("RECOVERY FILE BELONGS TO ANOTHER HOST",
                            "\u6062\u590d\u5b58\u6863\u4e0e\u5f53\u524d\u4e3b\u673a\u4e0d\u5339\u914d");
                    else if (pendingClientJournal.epoch != sessionEpoch || pendingClientJournal.floor > myFloor)
                        problem = MenuText("HOST RUN DOES NOT MATCH RECOVERY FILE",
                            "\u4e3b\u673a\u5bf9\u5c40\u4e0e\u6062\u590d\u5b58\u6863\u4e0d\u5339\u914d");
                    if (problem != null)
                    {
                        joinClock.ResetConnectedAt();
                        networkMenuStatus.Text = problem;
                        return;
                    }
                }
                networkMenuStatus.Text = MenuText("CONNECTED", "\u5df2\u8fde\u63a5");
                if (joinClock.ConnectedAt < 0f) joinClock.MarkConnected(Time.unscaledTime);
                if (Time.unscaledTime - joinClock.ConnectedAt > 0.35f)
                {
                    foyerLobbySelection.Collapse();
                    EnterFoyerFromNetworkMenu();
                }
                return;
            }
            joinClock.ResetConnectedAt();
            // R13.4：Steam 客户端在房间里等房主开始——这句话必须说清楚，否则玩家看到
            // "正在连接"会以为是自己网络的问题（房主此时还在房间页邀请好友）。
            if (activeTransportKind == TransportKind.Steam && steamLobby != null
                && steamLobby.CurrentLobbyId.Length > 0)
            {
                networkMenuStatus.Text = steamLobby.Phase == SteamLobbyPhase.LobbyReady
                    ? MenuText("IN THE ROOM - WAITING FOR THE HOST TO START",
                        "\u5df2\u8fdb\u5165\u623f\u95f4\uff0c\u7b49\u5f85\u4e3b\u673a\u5f00\u59cb\u6e38\u620f")
                    : MenuText("CONNECTING OVER STEAM P2P", "\u6b63\u5728\u901a\u8fc7 Steam P2P \u8fde\u63a5");
                return;
            }
            networkMenuStatus.Text = !string.IsNullOrEmpty(linkError)
                ? linkError == "Session full (4/4)." ? MenuText("ROOM FULL (4/4)", "\u623f\u95f4\u5df2\u6ee1 (4/4)") : linkError
                : Time.unscaledTime - joinClock.ConnectStarted > PeerTimeout
                    ? MenuText("NO RESPONSE FROM HOST", "\u4e3b\u673a\u6682\u65e0\u54cd\u5e94")
                    : MenuText("CONNECTING TO ", "\u6b63\u5728\u8fde\u63a5 ") + manualPeer;
        }

        private void ClearNativeNetworkMenu()
        {
            CloseNativeNetworkMenu(false);
            if (networkMenu != null) UnityEngine.Object.Destroy(networkMenu.gameObject);
            if (menuTailState.networkInputMaterial != null) UnityEngine.Object.Destroy(menuTailState.networkInputMaterial);
            networkMenu = null;
            menuTailState.networkInputMaterial = null;
            networkMenuJoinView.ReleaseMainMenu();
            // 大厅控件挂在 networkMenu 下，面板销毁后要重建（懒建标志一并复位）。
            steamBoardCache.ClearForRebuild();
            lobbyPanelState.Presentation.ClearMemberControls();
            networkMenuJoinView.ReleaseCopyButton();
            networkSteamRoomNameInput = null;
            networkSteamRoomRows = null;
            browserControls.ClearForRebuild();
            lobbyChrome.ClearForRebuild();
            ClearBrowserPresentation();
        }
    }
}
