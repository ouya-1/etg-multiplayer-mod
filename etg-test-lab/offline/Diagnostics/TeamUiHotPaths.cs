using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    static class Time { public const float unscaledTime = 10, realtimeSinceStartup = 12; }
    static class Screen { public const int width = 1280, height = 720; }
    static class Cursor { public static bool visible; public static CursorLockMode lockState; }
    enum CursorLockMode { None }
    enum TextAnchor { MiddleLeft, MiddleCenter, MiddleRight }
    struct Rect
    {
        public float x, y, width, height;
        public Rect(float left, float top, float wide, float high) { x = left; y = top; width = wide; height = high; }
    }
    struct Vector2 { public float x, y; public Vector2(float left, float top) { x = left; y = top; } }
    struct Color { public static Color white; public Color(float red, float green, float blue, float alpha) { } }
    enum KeyCode { None, F8, F9 }
    class GUIStyle { public GUIStyle normal { get { return this; } } public Color textColor; }
    static class Texture2D { public static object whiteTexture; }
    struct Color32
    {
        public Color32(int red, int green, int blue, int alpha) { }
        public static implicit operator Color(Color32 value) { return Color.white; }
    }
    static class Mathf
    {
        public static float Round(float value) { return (float)Math.Round(value); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
        public static float Max(float first, float second) { return Math.Max(first, second); }
        public static int Max(int first, int second) { return Math.Max(first, second); }
        public static float Min(float first, float second) { return Math.Min(first, second); }
    }
    static class GUI
    {
        public static Color color;
        public static string label;
        public static int icons;
        public static void Label(Rect rect, string text, GUIStyle style) { label = text; }
        public static void DrawTexture(Rect rect, object texture) { }
        public static void DrawTextureWithTexCoords(Rect rect, object texture, Rect uv, bool alpha) { icons++; }
        public static string title;
        public delegate void WindowFunction(int id);
        public static void Window(int id, Rect win, WindowFunction callback, string text) { title = text; callback(id); }
    }
}

namespace EtgMultiplayer
{
    static class UiSkin
    {
        public static void ShadowLabel(Rect rect, string text, GUIStyle style) { UiTheme.labels.Add(text); }
    }
    enum UiButtonKind { Danger, Primary, Secondary }
    static class UiTheme
    {
        public static Color Surface, SurfaceRaised, Border, BrassBright, BrassDeep, Muted, Line, Backdrop,
            Crimson, CrimsonDeep, Faint, Ink, Band;
        public static Color32 Mint, Sky, Brass;
        public static readonly List<string> labels = new List<string>();
        public static void VerticalGradient(Rect area, Color32 top, Color bottom, int steps) { }
        public static void Fill(Rect area, Color ink) { }
        public static void Frame(Rect area, Color ink, float width) { }
        public static void Panel(Rect area, Color surface, Color border, float scale) { }
        public static Color WithAlpha(Color ink, float alpha) { return ink; }
        public static void Label(Rect area, string text, int size, Color ink, TextAnchor anchor, bool bold) { labels.Add(text); }
        public static void Chip(Rect area, string text, int size, Color ink, Color background) { labels.Add(text); }
        public static void ShadowedLabel(Rect area, string text, int size, Color ink, TextAnchor anchor, bool bold, float scale) { }
        public static bool Button(Rect area, string text, int size, bool enabled, UiButtonKind kind) { return false; }
    }

    public partial class EtgMultiplayerPlugin
    {
        internal class PickupObject { }
        class Projectile { }
        internal class tk2dSpriteCollectionData { }
        class SynergyCompletionItem : PickupObject { }
        enum CustomSynergyType { HIDDEN_TECH_FLARE }
        class SynergyEntry { public enum SynergyActivation { ACTIVE, INACTIVE, DEMO } }
        class AdvancedSynergyEntry
        {
            public List<CustomSynergyType> bonusSynergies = new List<CustomSynergyType> { CustomSynergyType.HIDDEN_TECH_FLARE };
            public List<int> MandatoryGunIDs = new List<int>{7}, MandatoryItemIDs = new List<int>{9},
                OptionalGunIDs = new List<int>{15}, OptionalItemIDs = new List<int>{13};
            public SynergyEntry.SynergyActivation ActivationStatus;
            public bool IgnoreLichEyeBullets, ActiveWhenGunUnequipped, RequiresAtLeastOneGunAndOneItem;
            public int NumberObjectsRequired = 2;
        }
        class AdvancedSynergyDatabase { public AdvancedSynergyEntry[] synergies; }
        class GameManager
        {
            public static bool HasInstance = true;
            public static GameManager Instance = new GameManager();
            public object PrimaryPlayer = new object();
            public AdvancedSynergyDatabase SynergyManager = new AdvancedSynergyDatabase();
        }
        static class PickupObjectDatabase
        {
            public static int reads;
            static readonly SynergyCompletionItem completion = new SynergyCompletionItem();
            public static PickupObject GetById(int id) { reads++; return id == 99 ? completion : null; }
        }
        class PlayerVitals { public string equipText = "7,9,11,13"; public byte flags; public float lastPacket = 10; }
        class RemoteWeaponDescriptor { public bool present = true; public int gunId = 7, secondaryGunId = 7, secondaryFlags; }
        static class PlayerController
        {
            public static bool AnyoneHasActiveBonusSynergy(CustomSynergyType synergy, out int count) { count = 0; return false; }
        }
        static EtgMultiplayerPlugin Instance;
        int mySlot;
        const float PeerTimeout = 5;
        readonly Dictionary<int,Peer> remotePlayers = new Dictionary<int,Peer>();
        readonly Dictionary<int,PlayerVitals> playerVitals = new Dictionary<int,PlayerVitals>();
        readonly RemoteWeaponDescriptor weapon = new RemoteWeaponDescriptor();
        bool down, dead;
        bool IsCoopDown(int slot) { return down; }
        bool IsSlotDownOrDeadForMastery(int slot) { return dead; }
        RemoteWeaponDescriptor DescriptorFor(int slot) { return weapon; }
        bool HasBonus() { return RemoteHasLoadoutSynergy(1, CustomSynergyType.HIDDEN_TECH_FLARE); }
        void TeamBehavior()
        {
            Instance = this;
            var peer = peers[address] = new Peer();
            var entry = new AdvancedSynergyEntry();
            var database = GameManager.Instance.SynergyManager;
            database.synergies = new[] { entry };
            var vitals = playerVitals[1] = new PlayerVitals();
            int count;
            Check(ScopedTeamSynergy(CustomSynergyType.HIDDEN_TECH_FLARE, out count) && count == 1, "remote slot");
            sessionStarted = false;
            Check(!ScopedTeamSynergy(CustomSynergyType.HIDDEN_TECH_FLARE, out count), "stopped session");
            sessionStarted = true;
            peers.Clear(); Check(!HasBonus(), "disconnected"); peers[address] = peer;
            down = true; Check(!HasBonus(), "down"); down = false;
            dead = true; Check(!HasBonus(), "host death"); dead = false;
            peer.recoveryRequired = true; Check(!HasBonus(), "recovery"); peer.recoveryRequired = false;
            peer.hostResumeRequired = true; Check(!HasBonus(), "resume"); peer.hostResumeRequired = false;
            peer.transportRecoveryPending = true; Check(!HasBonus(), "pending"); peer.transportRecoveryPending = false;
            peer.lastRx = PeerTimeout; Check(!HasBonus(), "timeout"); peer.lastRx = 0;
            vitals.lastPacket = 6.9f; Check(!HasBonus(), "stale"); vitals.lastPacket = 7;
            vitals.flags = 1; Check(!HasBonus(), "flagged"); vitals.flags = 0;
            weapon.gunId = 12; Check(!HasBonus(), "unequipped");
            weapon.secondaryFlags = 1; Check(HasBonus(), "secondary");
            weapon.present = false; remotePlayers[1] = new Peer { remoteGunId = 7 }; Check(HasBonus(), "fallback gun");
            vitals.equipText = "7,11"; Check(!HasBonus(), "changed equipment");
            vitals.equipText = "7,99"; Check(HasBonus(), "completion item");
            entry.IgnoreLichEyeBullets = true; Check(!HasBonus(), "ignored completion");
            entry.IgnoreLichEyeBullets = false;
            entry.ActivationStatus = SynergyEntry.SynergyActivation.DEMO; Check(!HasBonus(), "demo");
            entry.ActivationStatus = SynergyEntry.SynergyActivation.INACTIVE; Check(!HasBonus(), "inactive");
            entry.ActivationStatus = SynergyEntry.SynergyActivation.ACTIVE;
            playerVitals[1] = new PlayerVitals { equipText = "9,11" };
            Check(!HasBonus(), "new occupant");
            IsClient = true; mySlot = 1; peers.Clear(); playerVitals[1].equipText = "7,9";
            Check(HasBonus() && !ScopedTeamSynergy(CustomSynergyType.HIDDEN_TECH_FLARE, out count), "client excludes self");
            mySlot = 2; remotePlayers[1].lastRx = PeerTimeout;
            Check(!HasBonus(), "client stale remote");
            remotePlayers[1].lastRx = 0;
            Check(HasBonus(), "client ready");
        }

        void TeamMeasurements()
        {
            var database = GameManager.Instance.SynergyManager;
            var miss = new AdvancedSynergyEntry { NumberObjectsRequired = 99 };
            var hit = new AdvancedSynergyEntry();
            database.synergies = new[] { miss, miss, miss, hit };
            playerVitals[1] = new PlayerVitals();
            PickupObjectDatabase.reads = 0;
            Check(HasBonus(), "last entry");
            Console.WriteLine("synergy-db-reads=" + PickupObjectDatabase.reads);
#if !BASELINE
            Check(PickupObjectDatabase.reads == 4, "one scan per query");
#endif
            Measure("synergy-hit", HasBonus);
            playerVitals[1].equipText = "7,11,13,17";
            Measure("synergy-miss", () => !HasBonus());
        }

        string tag = "alpha", title = "Loot";
        enum DropInfoLabel { Scroll }
        KeyCode DropInfoToggleKey = KeyCode.F8;
        string scroll = "Scroll", cycle = "Cycle";
        string DropInfoTextLabel(DropInfoLabel label) { return scroll; }
        string DropInfoTextCycleHint() { return cycle; }
        static bool DropInfoIsEnglish() { return english; }
        class BodyStyles { public GUIStyle Hint = new GUIStyle(); }
        readonly BodyStyles dropInfoBodyStyles = new BodyStyles();
        readonly GUIStyle dropInfoScrollCueStyle = new GUIStyle(), dropInfoIconFallbackStyle = new GUIStyle();
        class SettlementIcon { public object texture; public Rect uv; }
        SettlementIcon icon;
        SettlementIcon DropInfoIcon(DropInfoRow row) { return icon; }
        SettlementIcon MinimapDockTooltipIcon(DropInfoRow row) { return icon; }
        Rect FitDropInfoIcon(Rect cell, SettlementIcon current) { return cell; }
        int panelCalls, pickupHighlightSelection;
        readonly List<int> pickupHighlightCandidates = new List<int> { 1, 2, 3 };
        static bool english = true;
        static string MenuText(string englishText, string chinese) { return english ? englishText : chinese; }
        string DropInfoTextTitle() { return title; }
        void DrawPanel(int id) { Check(id == WindowId, "window id"); panelCalls++; }
        struct Page : TeamSettlementRenderer.IPage
        {
            public SettlementViewRow row;
            public string character;
            public int RowCount { get { return 1; } }
            public TeamSettlementRenderer.IRow RowAt(int index) { return row; }
            public Guid Identity(TeamSettlementRenderer.IRow value) { return new Guid(1,0,0,0,0,0,0,0,0,0,0); }
            public string Character(TeamSettlementRenderer.IRow value) { return character; }
            public int LocalSlot { get { return 1; } }
            public bool Duel { get { return false; } }
            public bool Victory { get { return false; } }
            public int Winner { get { return -1; } }
            public bool Finalized { get { return false; } }
            public bool Client { get { return true; } }
            public string DifficultyBadge() { return ""; }
            public string SummaryDamage { get { return "1.0"; } }
            public string SummaryDuration { get { return "0"; } }
            public string SummaryBosses { get { return "0"; } }
            public string DetailLine { get { return ""; } }
            public float Scale(Vector2 screen) { return 1; }
            public string Text(string primary, string secondary) { return MenuText(primary, secondary); }
            public Color SlotColor(int slot) { return Color.white; }
            public void PrepareIcons() { }
            public void Portrait(TeamSettlementRenderer.IRow value, Rect area) { }
            public void ItemIcon(int slot, int pickupId, Rect area, float scale, Color previous) { }
            public void CardDrawn() { }
            public void Report(int count) { Check(count == 1, "one participant"); }
            public void Leave() { throw new InvalidOperationException(); }
            public void Restart() { throw new InvalidOperationException(); }
        }
        readonly TeamSettlementRenderer renderer = new TeamSettlementRenderer();
        Page page = new Page { character = "Pilot", row = new SettlementViewRow { slot = 1, present = true, label = "Ada",
            badge = "Kills 2", hasResources = true, healthLine = "2.0", armorLine = "1", keysLine = "3", currencyLine = "5" } };
        bool DrawCard(string expected)
        {
            UiTheme.labels.Clear();
            renderer.DrawTeamSettlement(page);
            return UiTheme.labels.Contains(expected);
        }
        void UiBehavior()
        {
            Panel(new Rect());
            Check(GUI.title == "Co-op Panel  v" + PluginVersion + "  [alpha]", "panel tag");
            tag = ""; Panel(new Rect()); Check(GUI.title == "Co-op Panel  v" + PluginVersion, "empty tag");
            english = false; Panel(new Rect()); Check(GUI.title == "联机面板  v" + PluginVersion && panelCalls == 3, "panel language and input");
            english = true;
            Check(DropInfoHeaderTag() == "Loot · 1/3", "custom title");
            pickupHighlightSelection++; Check(DropInfoHeaderTag() == "Loot · 2/3", "selection change");
            title = "掉落物"; Check(DropInfoHeaderTag() == "2/3", "default title");
            pickupHighlightCandidates.Clear(); Check(DropInfoHeaderTag() == "", "zero candidates");
            UiTheme.labels.Clear(); DropHints(true, true);
            Check(UiTheme.labels[0] == "▼ Scroll" && UiTheme.labels[1] == "Cycle · [F8] Hide Info", "initial hints");
            dropInfoState.dropInfoScroll.y = 68; DropInfoToggleKey = KeyCode.None;
            UiTheme.labels.Clear(); DropHints(true, true);
            Check(UiTheme.labels[0] == "▲ End of Entry" && UiTheme.labels[1] == "Cycle", "end cue, no hotkey");
            dropInfoState.dropInfoScroll.y = 67; english = false; DropInfoToggleKey = KeyCode.F9;
            cycle = "切换"; scroll = "滚动";
            UiTheme.labels.Clear(); DropHints(true, true);
            Check(UiTheme.labels[0] == "▼ 滚动" && UiTheme.labels[1] == "切换 · [F9] 隐藏图鉴", "new hints");
            english = true;
            UiTheme.labels.Clear(); DropHints(false, true);
            Check(UiTheme.labels.Count == 1 && UiTheme.labels[0] == "切换 · [F9] Hide Info", "language only");
            var item = new DropInfoRow { name = "Alpha" };
            DrawDropInfoIcon(item, new Rect()); Check(GUI.label == "A", "drop fallback");
            item.name = "Beta"; DrawMinimapDockTooltipIcon(item, new Rect()); Check(GUI.label == "B", "tooltip fallback");
            icon = new SettlementIcon { texture = new object() };
            int icons = GUI.icons;
            DrawDropInfoIcon(item, new Rect()); DrawMinimapDockTooltipIcon(item, new Rect());
            Check(GUI.icons == icons + 2, "icon recovered");
            Check(DrawCard("HP 2.0  Armor 1  Keys 3  Shells 5") && UiTheme.labels.Contains("P2")
                && UiTheme.labels.Contains("Pilot  ·  Kills 2") && UiTheme.labels.Contains("YOU"), "card text");
            english = false; page.character = "领航员";
            Check(DrawCard("生命 2.0  护甲 1  钥匙 3  金币 5") && UiTheme.labels.Contains("领航员  ·  Kills 2"), "live locale");
            page.row = new SettlementViewRow { slot = 1, label = "Eve", badge = "-", participation = "10%" };
            page.character = "";
            Check(DrawCard("参战 10%") && UiTheme.labels.Contains("Eve") && UiTheme.labels.Contains("离线") && UiTheme.labels.Contains("-"), "replacement offline row");
            english = true;
        }
        void UiMeasurements()
        {
            Measure("panel", delegate {
                int before = panelCalls;
                Panel(new Rect());
                return GUI.title == "Co-op Panel  v" + PluginVersion + "  [alpha]" && panelCalls == before + 1;
            });
            Measure("drop-tag", () => DropInfoHeaderTag() == "Loot · 1/3");
            Measure("drop-hints", delegate {
                UiTheme.labels.Clear(); DropHints(true, true);
                return UiTheme.labels[0] == "▼ Scroll" && UiTheme.labels[1] == "Cycle · [F8] Hide Info";
            });
            var item = new DropInfoRow { name = "Alpha" };
            Measure("drop-tooltip-fallback", delegate {
                DrawDropInfoIcon(item, new Rect()); DrawMinimapDockTooltipIcon(item, new Rect());
                return GUI.label == "A";
            });
            Measure("settlement", () => DrawCard("HP 2.0  Armor 1  Keys 3  Shells 5"));
        }
    }
}
