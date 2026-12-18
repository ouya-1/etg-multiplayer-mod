using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using UnityEngine;

namespace EtgMultiplayer
{
    // The runner separately checks the product's 0.<CompatibilityGen>.<DeploySeq> rule.
    internal static class WireProtocol { public const byte Revision = 77; public const int CompatibilityRevision = 78; }

    // Palette double: only the tokens the badge reads (the real ones live in EtgMultiplayerUiTheme.cs).
    internal static class UiTheme
    {
        internal static readonly Color Surface = new Color(0.1f, 0.08f, 0.14f, 1f);
        internal static readonly Color Brass = new Color(0.87f, 0.69f, 0.36f, 1f);
        internal static readonly Color Ink = new Color(0.95f, 0.92f, 0.84f, 1f);
        internal static Color WithAlpha(Color color, float alpha) { color.a = alpha; return color; }
    }

    public partial class EtgMultiplayerPlugin : VersionBadge.IView
    {
        public const string PluginVersion = "9.78.4";
        private static dfPanel networkMenu, foyerLobbyPanel;
        private static bool panelOpen, settlementVisible;
        private readonly VersionBadge versionBadgeTailState = new VersionBadge();
        bool VersionBadge.IView.NetworkMenuVisible { get { return networkMenu != null && networkMenu.IsVisible; } }
        bool VersionBadge.IView.CoveringPanelVisible
        {
            get { return (foyerLobbyPanel != null && foyerLobbyPanel.IsVisible) || panelOpen || settlementVisible; }
        }
        private static readonly System.Reflection.FieldInfo identityField = typeof(VersionBadge).GetField("versionBadgeDllTag",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        private static string Identity
        {
            get { return (string)identityField.GetValue(null); }
            set { identityField.SetValue(null, value); }
        }
        private static int checks, failures;
        private static void Check(bool ok, string label)
        {
            checks++;
            if (!ok) { failures++; Console.WriteLine("FAIL " + label); }
        }

        public static int Main()
        {
            Check(typeof(VersionBadge).DeclaringType == null && typeof(VersionBadge).IsNotPublic
                && typeof(VersionBadge).IsSealed && !typeof(VersionBadge).IsAbstract, "standalone sealed owner");
            Check(identityField != null && Array.IndexOf(identityField.GetRequiredCustomModifiers(),
                typeof(System.Runtime.CompilerServices.IsVolatile)) >= 0, "static volatile identity publication");
            Check(VersionBadge.VersionBadgeText("0.143.0", 143, null) == "联机 Mod v0.143.0 · 协议 143", "text without identity");
            Check(VersionBadge.VersionBadgeText("0.143.0", 143, "") == "联机 Mod v0.143.0 · 协议 143", "empty identity ignored");
            Check(VersionBadge.VersionBadgeText("0.143.0", 143, "54EB31AA") == "联机 Mod v0.143.0 · 协议 143 · 54EB31AA",
                "text with identity");
            Check(VersionBadge.VersionDigestTag(new byte[] { 0x54, 0xEB, 0x31, 0xAA, 0x07 }) == "54EB31AA", "digest prefix upper hex");
            Check(VersionBadge.VersionDigestTag(new byte[] { 0x00, 0x0A, 0xB0, 0x01 }) == "000AB001", "digest keeps leading zeros");
            Check(VersionBadge.VersionDigestTag(new byte[] { 1, 2, 3 }) == null && VersionBadge.VersionDigestTag(null) == null, "short digest");

            EtgMultiplayerPlugin mod = new EtgMultiplayerPlugin();
            Identity = null;
            Event.current.type = EventType.Layout;
            mod.versionBadgeTailState.DrawVersionBadge(mod);
            Check(GUI.labels == 0 && GUIStyle.calcCalls == 0, "layout pass skipped");

            Event.current.type = EventType.Repaint;
            GUI.matrix = new Matrix4x4 { value = 99 };
            GUI.depth = 17;
            GUI.color = new Color(.1f, .2f, .3f, .4f);
            GUI.contentColor = new Color(.5f, .6f, .7f, .8f);
            Color color = GUI.color, content = GUI.contentColor;
            mod.versionBadgeTailState.DrawVersionBadge(mod);
            Check(GUI.text == "联机 Mod v9.78.4 · 协议 78 · wire 77", "draws the real constants");
            float expectedWidth = GUIStyle.WidthOf(GUI.text);
            Check(GUI.bounds.width == expectedWidth && GUI.bounds.x == 960 - 6 - expectedWidth
                && GUI.bounds.y == 28 && GUI.bounds.height == 18, "right-aligned under the clock");
            Check(GUI.bounds.y >= 6 + 20, "does not overlap the clock cell");
            Check(GUI.matrix.value == 99 && GUI.depth == 17 && GUI.color.Equals(color)
                && GUI.contentColor.Equals(content), "GUI state restored");
            Check(GUI.style != null && GUI.style.fontSize == 11 && !GUI.style.wordWrap, "fixed nonwrapping style");

            int calc = GUIStyle.calcCalls;
            mod.versionBadgeTailState.DrawVersionBadge(mod);
            mod.versionBadgeTailState.DrawVersionBadge(mod);
            Check(GUIStyle.calcCalls == calc, "no re-measure while identity unchanged");

            Identity = "54EB31AA";
            mod.versionBadgeTailState.DrawVersionBadge(mod);
            Check(GUI.text == "联机 Mod v9.78.4 · 协议 78 · 54EB31AA · wire 77", "identity appears once known");
            Check(GUIStyle.calcCalls == calc + 1, "re-measured exactly once");
            Check(GUI.bounds.x == 960 - 6 - GUIStyle.WidthOf(GUI.text), "wider text stays right-aligned");

            AppDomain.CurrentDomain.SetData("ETGM_UI_EN", true);
            mod.versionBadgeTailState.DrawVersionBadge(mod);
            Check(GUI.text == "Co-op Mod v9.78.4 · Proto 78 · 54EB31AA · wire 77" && GUIStyle.calcCalls == calc + 2,
                "language change invalidates the measured width");
            mod.versionBadgeTailState.DrawVersionBadge(mod);
            Check(GUIStyle.calcCalls == calc + 2, "unchanged language reuses cached width");
            AppDomain.CurrentDomain.SetData("ETGM_UI_EN", null);
            mod.versionBadgeTailState.DrawVersionBadge(mod);
            Check(GUIStyle.calcCalls == calc + 3 && GUI.text.StartsWith("联机 Mod"), "restoring language invalidates once");

            foreach (int width in new int[] { 640, 1280, 1920, 3840 })
            {
                Screen.width = width;
                mod.versionBadgeTailState.DrawVersionBadge(mod);
                Check(GUI.bounds.x + GUI.bounds.width == width - 6, "right edge at width " + width);
            }
            Screen.width = 200;
            mod.versionBadgeTailState.DrawVersionBadge(mod);
            Check(GUI.bounds.x >= 6 && GUI.bounds.width <= 200 - 12, "clamped on a narrow screen");

            // 2026-10-28：前厅集结面板/联机面板/结算页显示时角标落到左下角（不压「返回」按钮），
            // 其余时候仍在右上角。只读已有界面页的状态，不新建控件。
            Screen.width = 960;
            networkMenu = new dfPanel { IsVisible = true };
            mod.versionBadgeTailState.DrawVersionBadge(mod);
            Check(GUI.bounds.x == 6 && GUI.bounds.y == 540 - 6 - 18, "left corner before the lobby lays out its slot");
            Check(GUI.style.alignment == TextAnchor.MiddleLeft, "left corner text aligns left");
            // #365（2026-10-29 实机 960x540）：大厅给出底栏空位后（设计 506..944 × 0.75 = 379.5..708），
            // 角标居中落在空位里、贴底，不再压左下角的「房间号加入 / 复制房间号」。
            mod.versionBadgeTailState.LobbySlot = new Rect(379.5f, 475.5f, 328.5f, 64.5f);
            mod.versionBadgeTailState.DrawVersionBadge(mod);
            Check(GUI.bounds.y == 28f && GUI.bounds.x + GUI.bounds.width == 954f, "clear lobby uses the top rail");
            GameUIRoot.Instance = new GameUIRoot { PauseMenuPanel = new dfPanel {
                controller = new PauseMenuController { metaCurrencyPanel = new dfPanel { bounds = new Rect(840, 12, 56, 76) } }
            } };
            mod.versionBadgeTailState.TickHudCorner();
            mod.versionBadgeTailState.DrawVersionBadge(mod);
            float slotBadge = GUI.bounds.width;
            Check(GUI.bounds.y == 540 - 6 - 18 && GUI.bounds.x >= 379.5f
                && GUI.bounds.x + slotBadge <= 379.5f + 328.5f, "lobby badge inside the bottom-band slot");
            Check(Math.Abs(GUI.bounds.x + slotBadge / 2f - (379.5f + 328.5f / 2f)) <= 1f, "lobby badge centered in the slot");
            Check(GUI.bounds.x + slotBadge <= 717f, "lobby badge left of the right-hand bottom button at 960x540");
            Rect squeezed = VersionBadge.VersionBadgeBounds(960, 540, 300f, VersionBadge.VersionBadgeLobbySlot, new Rect(400f, 470f, 100f, 70f));
            Check(squeezed.x == 400f, "badge wider than the slot starts at the slot's left edge");
            mod.versionBadgeTailState.LobbySlot = new Rect(400f, 470f, 100f, 70f);
            mod.versionBadgeTailState.DrawVersionBadge(mod);
            Check(GUI.bounds.x == 400f && GUI.bounds.width == 100f, "crowded lobby clamps to its real slot");
            GameUIRoot.Instance = null;
            mod.versionBadgeTailState.TickHudCorner();
            networkMenu.IsVisible = false;
            mod.versionBadgeTailState.DrawVersionBadge(mod);
            Check(GUI.bounds.x + GUI.bounds.width == 954 && GUI.bounds.y == 28, "right corner when nothing covers it");
            mod.versionBadgeTailState.LobbySlot = new Rect(0, 0, 0, 0);
            foyerLobbyPanel = new dfPanel { IsVisible = true };
            mod.versionBadgeTailState.DrawVersionBadge(mod);
            Check(GUI.bounds.x == 6, "left corner while the foyer assembly panel is up");
            foyerLobbyPanel = null;
            panelOpen = true;
            mod.versionBadgeTailState.DrawVersionBadge(mod);
            Check(GUI.bounds.x == 6, "left corner while the F9 panel is up");
            panelOpen = false;
            settlementVisible = true;
            mod.versionBadgeTailState.DrawVersionBadge(mod);
            Check(GUI.bounds.x == 6, "left corner on the settlement page");
            settlementVisible = false;
            networkMenu = null;
            // #365：联机面板（GUI.Window，y=12 起，总画在角标之上）下沿必须在左下角角标上沿之上。
            foreach (int height in new int[] { 540, 600, 720, 768, 1080 })
            {
                float panelBottom = 12f + Mathf.Min(520f, VersionBadge.PanelMaxHeightAboveBadge(height));
                float badgeTop = height - 6f - 18f;
                Check(panelBottom <= badgeTop - 4f, "F9 panel clears the badge at height " + height
                    + " (panel bottom " + panelBottom + ", badge top " + badgeTop + ")");
            }
            Check(Mathf.Min(520f, VersionBadge.PanelMaxHeightAboveBadge(1080)) == 520f, "F9 panel keeps its full height at 1080");

            int labels = GUI.labels;
            Screen.width = 120;
            mod.versionBadgeTailState.DrawVersionBadge(mod);
            Check(GUI.labels == labels, "tiny viewport skipped");
            Screen.width = 960;
            Event saved = Event.current;
            Event.current = null;
            mod.versionBadgeTailState.DrawVersionBadge(mod);
            Check(GUI.labels == labels, "null event skipped");
            Event.current = saved;

            GUI.fail = true;
            try { mod.versionBadgeTailState.DrawVersionBadge(mod); } catch (InvalidOperationException) { }
            GUI.fail = false;
            Check(GUI.matrix.value == 99 && GUI.depth == 17 && GUI.color.Equals(color)
                && GUI.contentColor.Equals(content), "draw failure restores state");

            // Background identity: the real SHA256 of a real file, computed off the calling thread.
            string path = Path.Combine(Path.GetTempPath(), "etgm-version-badge-" + Guid.NewGuid().ToString("N") + ".bin");
            byte[] bytes = new byte[300000];
            for (int i = 0; i < bytes.Length; i++) bytes[i] = (byte)(i * 31 + 7);
            File.WriteAllBytes(path, bytes);
            string expected;
            using (SHA256 sha = SHA256.Create()) expected = VersionBadge.VersionDigestTag(sha.ComputeHash(bytes));
            try
            {
                Identity = null;
                VersionBadge.BeginVersionBadgeIdentity(path);
                for (int i = 0; i < 500 && Identity == null; i++) Thread.Sleep(10);
                Check(Identity == expected, "background SHA256 prefix " + Identity + " vs " + expected);
            }
            finally { File.Delete(path); }

            Identity = null;
            VersionBadge.BeginVersionBadgeIdentity(null);
            VersionBadge.BeginVersionBadgeIdentity("");
            VersionBadge.BeginVersionBadgeIdentity(Path.Combine(Path.GetTempPath(), "etgm-missing-" + Guid.NewGuid().ToString("N")));
            Thread.Sleep(200);
            Check(Identity == null, "missing file leaves identity unknown");

            CheckHudCorner();
            Console.WriteLine("VERSION-BADGE checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }

        private static void CheckHudCorner()
        {
            Type view = typeof(HudCornerAvoidanceView);
            Check(view.DeclaringType == null && view.IsNotPublic && view.IsAbstract && view.IsSealed,
                "namespace-level internal static native HUD measurement");
            Type geometry = typeof(HudCornerGeometry);
            Check(geometry.DeclaringType == null && geometry.IsNotPublic && geometry.IsAbstract && geometry.IsSealed,
                "namespace-level internal static HUD geometry");
            Check(HudCornerGeometry.HudCornerCrowded(960, 833, 5, 835, 7), "one pixel overlaps the reserved band");
            Check(!HudCornerGeometry.HudCornerCrowded(960, 832, 5, 834, 7), "touching the left edge is clear");
            Check(!HudCornerGeometry.HudCornerCrowded(960, 960, 5, 962, 7), "touching the right edge is clear");
            Check(!HudCornerGeometry.HudCornerCrowded(960, 840, 4, 842, 6), "touching the top edge is clear");
            Check(!HudCornerGeometry.HudCornerCrowded(960, 840, 46, 842, 48), "touching the bottom edge is clear");
            Check(HudCornerGeometry.HudCornerShiftFor(true, -2f) == 0f &&
                HudCornerGeometry.HudCornerShiftFor(false, 88f) == 0f, "no negative or uncrowded shift");

            // The container itself reaches 160; only the lowest *visible leaf* reaches 88.
            dfPanel panel = new dfPanel { bounds = new Rect(832, 0, 128, 160), Controls = new dfList<dfControl> {
                new dfControl { bounds = new Rect(840, 12, 56, 76) },
                new dfControl { bounds = new Rect(900, 4, 54, 44) },
                new dfControl { IsVisible = false, bounds = new Rect(840, 0, 50, 200) }
            } };
            GameUIRoot.Instance = new GameUIRoot { PauseMenuPanel = new dfPanel {
                controller = new PauseMenuController { metaCurrencyPanel = panel }
            } };
            EtgMultiplayerPlugin first = new EtgMultiplayerPlugin(), second = new EtgMultiplayerPlugin();
            first.versionBadgeTailState.TickHudCorner();
            Check(first.versionBadgeTailState.hudCornerShift == 88f && second.versionBadgeTailState.hudCornerShift == 0f, "tick shifts only its own instance");
            first.versionBadgeTailState.DrawVersionBadge(first);
            Check(GUI.bounds.y == 116f, "badge follows the measured shift");
            second.versionBadgeTailState.DrawVersionBadge(second);
            Check(GUI.bounds.y == 28f, "second badge stays in its default cell");
            second.versionBadgeTailState.TickHudCorner();
            GameUIRoot.Instance.Manager.RenderCamera.enabled = false;
            first.versionBadgeTailState.TickHudCorner();
            Check(first.versionBadgeTailState.hudCornerShift == 0f && second.versionBadgeTailState.hudCornerShift == 88f, "camera off clears only the ticking instance");
            GameUIRoot.Instance.Manager.RenderCamera.enabled = true;
            panel.IsVisible = false;
            Check(HudCornerAvoidanceView.MeasureShift() == 0f, "hidden panel is ignored");
            panel.IsVisible = true;
            GameUIRoot.Instance.Manager.RenderCamera.gameObject.activeInHierarchy = false;
            Check(HudCornerAvoidanceView.MeasureShift() == 0f, "inactive camera is ignored");
            GameUIRoot.Instance.Manager.RenderCamera.gameObject.activeInHierarchy = true;
            panel.Controls[0].throwOnMeasure = true;
            second.versionBadgeTailState.TickHudCorner();
            Check(second.versionBadgeTailState.hudCornerShift == 0f, "measurement exception clears the prior shift");
            panel.Controls[0].throwOnMeasure = false;
            GameUIRoot.Instance.Manager.RenderCamera = null;
            Check(HudCornerAvoidanceView.MeasureShift() == 0f, "missing camera is ignored");
            GameUIRoot.Instance = null;
            Check(HudCornerAvoidanceView.MeasureShift() == 0f, "no native root is ignored");
        }
    }
}

// Unity/dfGUI doubles: the real production tick, leaf walk and badge draw run on these inputs.
internal sealed class GameUIRoot
{
    internal static GameUIRoot Instance;
    internal static bool HasInstance { get { return Instance != null; } }
    internal HudManagerStub Manager = new HudManagerStub();
    internal dfPanel PauseMenuPanel;
}
internal sealed class HudManagerStub { internal Camera RenderCamera = new Camera(); }
internal sealed class PauseMenuController { internal dfPanel metaCurrencyPanel; }
internal sealed class dfList<T> : System.Collections.Generic.List<T> { }
internal class dfControl
{
    internal bool IsVisible = true;
    internal Rect bounds;
    internal dfList<dfControl> Controls;
    internal bool throwOnMeasure;
    internal Rect GetScreenRect()
    {
        if (throwOnMeasure) throw new InvalidOperationException("leaf measurement failed");
        return bounds;
    }
}
internal sealed class dfPanel : dfControl
{
    internal PauseMenuController controller;
    internal T GetComponent<T>() where T : class { return controller as T; }
}

namespace UnityEngine
{
    public sealed class Camera { public bool enabled = true; public GameObject gameObject = new GameObject(); }
    public sealed class GameObject { public bool activeInHierarchy = true; }
    public enum EventType { Layout, Repaint }
    public class Event { public static Event current = new Event(); public EventType type; }
    public static class Screen { public static int width = 960, height = 540; }
    public enum TextAnchor { MiddleRight, MiddleLeft }
    public class RectOffset { public RectOffset(int l, int r, int t, int b) { } }
    public static class Mathf
    {
        public static float Ceil(float f) { return (float)Math.Ceiling(f); }
        public static float Min(float a, float b) { return a < b ? a : b; }
        public static float Max(float a, float b) { return a > b ? a : b; }
        public static float Round(float f) { return (float)Math.Round(f); }
    }
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static Color white { get { return new Color(1, 1, 1, 1); } }
    }
    public struct Matrix4x4 { public int value; public static Matrix4x4 identity { get { return new Matrix4x4 { value = 1 }; } } }
    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float w, float h) { this.x = x; this.y = y; width = w; height = h; }
    }
    public class Texture2D { public static Texture2D whiteTexture = new Texture2D(); }
    public class GUIContent { public string text; public GUIContent(string t) { text = t; } }
    public class GUIStyle
    {
        public static int calcCalls;
        public int fontSize;
        public TextAnchor alignment;
        public RectOffset padding;
        public bool wordWrap;
        public StyleState normal = new StyleState();
        public GUIStyle() { }
        public GUIStyle(GUIStyle source) { }
        // Deterministic stand-in for text measurement: 6.5 px per char plus padding.
        public static float WidthOf(string text) { return (float)Math.Ceiling(text.Length * 6.5f + 12f); }
        public Vector2 CalcSize(GUIContent content) { calcCalls++; return new Vector2(text_width(content.text), 18); }
        private static float text_width(string text) { return text.Length * 6.5f + 12f; }
    }
    public class StyleState { public Color textColor; }
    public class GUISkin { public GUIStyle label = new GUIStyle(); }
    public static class GUI
    {
        public static Matrix4x4 matrix;
        public static Color color, contentColor;
        public static int depth, labels, backgrounds;
        public static bool fail;
        public static string text;
        public static Rect bounds;
        public static GUIStyle style;
        public static GUISkin skin = new GUISkin();
        public static void DrawTexture(Rect rect, Texture2D texture) { backgrounds++; }
        public static void Label(Rect rect, string label, GUIStyle s)
        {
            if (fail) throw new InvalidOperationException("draw failure");
            if (matrix.value != 1 || depth != -10000) throw new Exception("Inherited GUI state");
            labels++; text = label; bounds = rect; style = s;
        }
    }
}
