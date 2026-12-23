using System;
using System.Globalization;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
#if PROBE_CLOCK_STUB
        internal bool suppressSystemClock;
#endif
    }
}

namespace UnityEngine
{
    public enum EventType { Layout, Repaint }
    public class Event { public static Event current = new Event(); public EventType type; }
    public static class Screen { public static int width = 960, height = 540; }
    public enum TextAnchor { MiddleRight }
    public class RectOffset { public RectOffset(int l, int r, int t, int b) { } }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public bool Equals(Color other) { return r == other.r && g == other.g && b == other.b && a == other.a; }
        public static Color white { get { return new Color(1, 1, 1, 1); } }
    }
    public struct Matrix4x4 { public int value; public static Matrix4x4 identity { get { return new Matrix4x4 { value = 1 }; } } }
    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float w, float h) { this.x = x; this.y = y; width = w; height = h; }
    }
    public class Texture2D { public static Texture2D whiteTexture = new Texture2D(); }
    public class GUIStyle
    {
        public int fontSize;
        public TextAnchor alignment;
        public RectOffset padding;
        public bool wordWrap;
        public StyleState normal = new StyleState();
        public GUIStyle() { }
        public GUIStyle(GUIStyle source) { }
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
            if (matrix.value != 1 || depth != -10000 || !color.Equals(Color.white)
                || !contentColor.Equals(Color.white)) throw new Exception("Inherited GUI state");
            labels++; text = label; bounds = rect; style = s;
        }
    }
}

public sealed partial class RealPlayProbe
{
    private string role = "A";
    private static int checks, failures;
    private static void Check(bool ok, string text)
    { checks++; if (!ok) { failures++; Console.WriteLine("FAIL " + text); } }
    public static int Main()
    {
        RealPlayProbe probe = new RealPlayProbe();
        DateTimeOffset stamp = new DateTimeOffset(2026, 10, 2, 1, 23, 45, 678, TimeSpan.FromHours(8));
        var owner = new EtgMultiplayer.EtgMultiplayerPlugin();
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = owner;
        probe.SampleProbeClock(stamp);
        Check(!owner.suppressSystemClock && probe.probeClockLabel == null,
            "failed startup does not take clock ownership");
        probe.probeClockInitialized = true;
        System.Threading.Thread.CurrentThread.CurrentCulture = new CultureInfo("ar-SA");
        probe.SampleProbeClock(stamp);
        Check(probe.probeClockText == "01:23:45.678", "invariant local milliseconds");
        Check(owner.suppressSystemClock, "initialized sample takes clock ownership");
        Check(DateTimeOffset.Parse(probe.probeClockIso, CultureInfo.InvariantCulture) == stamp
            && probe.probeClockIso.EndsWith("+08:00"), "full date and UTC offset retained");
        probe.OnGUI();
        Check(GUI.labels == 0, "layout does not draw");
        Event.current.type = EventType.Repaint;
        GUI.matrix = new Matrix4x4 { value = 99 };
        GUI.color = new Color(0.2f, 0.3f, 0.4f, 0.5f);
        GUI.contentColor = new Color(0.1f, 0.2f, 0.3f, 0.4f);
        GUI.depth = 17;
        Color color = GUI.color, content = GUI.contentColor;
        probe.OnGUI();
        Check(GUI.text == "H 01:23:45.678", "host identity beside sampled clock");
        Check(GUI.bounds.x == 834 && GUI.bounds.y == 6 && GUI.bounds.width == 120
            && GUI.bounds.height == 20, "960 viewport top-right inset");
        Check(GUI.matrix.value == 99 && GUI.depth == 17 && GUI.color.Equals(color)
            && GUI.contentColor.Equals(content), "GUI state restored");
        GUIStyle style = GUI.style;
        Check(style.fontSize == 12 && !style.wordWrap && style.normal.textColor.Equals(Color.white),
            "compact nonwrapping readable label");
        probe.role = "B";
        probe.SampleProbeClock(stamp.AddMilliseconds(1));
        probe.OnGUI();
        Check(GUI.text == "C 01:23:45.679", "client identity beside sampled clock");
        Check(Object.ReferenceEquals(style, GUI.style), "style cached between frames");
        probe.role = "C";
        probe.SampleProbeClock(stamp.AddDays(1));
        Screen.width = 1920;
        probe.OnGUI();
        Check(GUI.text == "C 01:23:45.678" && GUI.bounds.x == 1794, "additional client and larger viewport");
        Check(probe.probeClockIso.StartsWith("2026-10-03"), "midnight date not ambiguous");
        probe.OnDisable();
        Check(!owner.suppressSystemClock && probe.probeClockLabel == null,
            "disable restores ordinary clock");
        probe.OnGUI();
        Check(!owner.suppressSystemClock, "disabled clock cannot retake ownership without sample");
        probe.SampleProbeClock(stamp);
        Check(owner.suppressSystemClock, "reenabled sampling reacquires clock");
        var replacement = new EtgMultiplayer.EtgMultiplayerPlugin();
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = replacement;
        probe.SampleProbeClock(stamp);
        Check(!owner.suppressSystemClock && replacement.suppressSystemClock,
            "replacement restores old owner and acquires new owner");
        probe.OnDestroy();
        probe.SampleProbeClock(stamp);
        Check(!replacement.suppressSystemClock && !probe.probeClockInitialized
            && probe.probeClockLabel == null, "destroy stops later sampling and restores clock");
        probe.probeClockInitialized = true;
        replacement.suppressSystemClock = true;
        probe.SampleProbeClock(stamp);
        probe.SampleProbeClock(stamp.AddSeconds(1));
        probe.StopProbeClock();
        Check(replacement.suppressSystemClock, "preexisting suppression restored without recapture");
        replacement.suppressSystemClock = false;
        probe.probeClockInitialized = true;
        probe.SampleProbeClock(stamp);
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = null;
        probe.SampleProbeClock(stamp);
        Check(!replacement.suppressSystemClock, "missing singleton restores former owner");
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = replacement;
        probe.SampleProbeClock(stamp);
        probe.StopProbeClock();
        probe.OnDisable();
        probe.OnDestroy();
        probe.OnGUI();
        Check(!replacement.suppressSystemClock, "finish and repeated cleanup remain idempotent");
        probe.probeClockInitialized = true;
        probe.SampleProbeClock(stamp);
        int labels = GUI.labels;
        Screen.width = 100;
        probe.OnGUI();
        Check(GUI.labels == labels, "invalid tiny viewport skipped");
        Screen.width = 960;
        GUI.fail = true;
        try { probe.OnGUI(); } catch (InvalidOperationException) { }
        Check(GUI.matrix.value == 99 && GUI.depth == 17 && GUI.color.Equals(color)
            && GUI.contentColor.Equals(content), "GUI state restored after failure");
        GUI.fail = false;
        probe.useProductClock = true;
        labels = GUI.labels;
        int backgrounds = GUI.backgrounds;
        probe.OnGUI();
        Check(GUI.labels == labels && GUI.backgrounds == backgrounds,
            "product mode never draws stale probe label");
        probe.SampleProbeClock(stamp);
        Check(!replacement.suppressSystemClock && probe.ordinaryClockOwner == null,
            "product mode releases former probe ownership");
        Check(probe.probeClockText == "01:23:45.678"
            && probe.probeClockIso == stamp.ToString("o", CultureInfo.InvariantCulture)
            && probe.probeClockLabel == null, "product mode retains log sample without overlay label");
        probe.OnGUI();
        Check(GUI.labels == labels && GUI.backgrounds == backgrounds,
            "product mode draws neither label nor background");
        var productOwner = new EtgMultiplayer.EtgMultiplayerPlugin();
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = productOwner;
        probe.SampleProbeClock(stamp);
        Check(!productOwner.suppressSystemClock && probe.ordinaryClockOwner == null,
            "product mode never suppresses replacement singleton");
        productOwner.suppressSystemClock = true;
        probe.SampleProbeClock(stamp);
        probe.OnDisable();
        Check(productOwner.suppressSystemClock,
            "product mode preserves external suppression");
        productOwner.suppressSystemClock = false;
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = null;
        probe.SampleProbeClock(stamp);
        Check(probe.probeClockText == "01:23:45.678" && probe.ordinaryClockOwner == null,
            "product mode samples without singleton");
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = productOwner;
        probe.useProductClock = false;
        probe.SampleProbeClock(stamp);
        Check(productOwner.suppressSystemClock && probe.probeClockLabel != null,
            "probe mode can reacquire after product mode");
        probe.useProductClock = true;
        probe.SampleProbeClock(stamp);
        probe.StopProbeClock();
        probe.OnDisable();
        probe.OnDestroy();
        probe.SampleProbeClock(stamp.AddHours(1));
        Check(!productOwner.suppressSystemClock && probe.probeClockLabel == null
            && probe.probeClockText == "01:23:45.678",
            "product mode repeated cleanup stops sampling");
        Console.WriteLine("PROBE-CLOCK checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
