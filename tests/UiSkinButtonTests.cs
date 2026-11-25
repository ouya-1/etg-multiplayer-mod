using System;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
    }

    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float horizontal, float vertical, float wide, float high)
        { x = horizontal; y = vertical; width = wide; height = high; }
        public bool Contains(Vector2 point)
        { return point.x >= x && point.x < x + width && point.y >= y && point.y < y + height; }
    }

    public enum EventType { MouseDown, MouseUp, MouseDrag, Used }
    public enum TextAnchor { MiddleCenter }
    public struct Color { }

    public sealed class Event
    {
        public static Event current;
        public EventType type;
        public int button, uses;
        public Vector2 mousePosition;
        public void Use() { uses++; type = EventType.Used; }
    }

    public sealed class GUIStyleState { public Color textColor; }
    public sealed class GUIStyle
    {
        public int fontSize;
        public TextAnchor alignment;
        public GUIStyleState normal = new GUIStyleState();
        public GUIStyle() { }
        public GUIStyle(GUIStyle source) { fontSize = source.fontSize; }
    }

    public sealed class GUISkin { public GUIStyle label = new GUIStyle(); }
    public static class GUI { public static GUISkin skin = new GUISkin(); }
}

namespace EtgMultiplayer
{
    internal static partial class UiSkin
    {
        private static readonly Color GoldBright = new Color();
        private static readonly Color Ink = new Color();

        public static void ResetButtonFixture()
        { armedButton = 0; buttonHover = false; buttonText = null; Event.current = null; }

        public static void DrawTipBase(Rect rect, bool hover) { }
        private static void ShadowLabel(Rect rect, string text, GUIStyle style) { }
    }

    internal static class UiSkinButtonTests
    {
        private static int cases, checks, failures;
        private static readonly Rect ButtonRect = new Rect(100f, 140f, 120f, 28f);
        private static readonly Vector2 Inside = new Vector2(160f, 154f);
        private static readonly Vector2 Outside = new Vector2(240f, 154f);

        private sealed class MouseStep
        {
            public EventType type;
            public int button;
            public bool inside, click, consumed;
        }

        private static MouseStep Down(int button, bool inside, bool consumed)
        { return new MouseStep { type = EventType.MouseDown, button = button, inside = inside, consumed = consumed }; }

        private static MouseStep Up(int button, bool inside, bool click, bool consumed)
        { return new MouseStep { type = EventType.MouseUp, button = button, inside = inside, click = click, consumed = consumed }; }

        private static MouseStep Drag(int button, bool inside)
        { return new MouseStep { type = EventType.MouseDrag, button = button, inside = inside }; }

        private static void Check(bool condition, string label)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + label);
        }

        private static void Run(string name, params MouseStep[] steps)
        {
            cases++;
            UiSkin.ResetButtonFixture();
            for (int index = 0; index < steps.Length; index++)
            {
                MouseStep step = steps[index];
                Event input = new Event { type = step.type, button = step.button,
                    mousePosition = step.inside ? Inside : Outside };
                Event.current = input;
                bool clicked = UiSkin.DrawButton(ButtonRect, "Leave Session", 13);
                string label = name + " step=" + (index + 1) + " " + step.type + " button=" + step.button;
                Check(clicked == step.click, label + " activation=" + step.click);
                Check(input.uses == (step.consumed ? 1 : 0)
                    && input.type == (step.consumed ? EventType.Used : step.type),
                    label + " consumed=" + step.consumed);
            }
        }

        public static int Main()
        {
            Run("left-normal-and-no-second-release", Down(0, true, true), Up(0, true, true, true),
                Up(0, true, false, false));
            Run("left-release-without-press", Up(0, true, false, false));
            Run("left-press-outside-release-inside", Down(0, false, false), Up(0, true, false, false));
            Run("left-release-outside-clears-press", Down(0, true, true), Up(0, false, false, false),
                Up(0, true, false, false));
            Run("left-drag-out-cancels-and-next-click-works", Down(0, true, true), Drag(0, false),
                Up(0, false, false, false), Up(0, true, false, false), Down(0, true, true), Up(0, true, true, true));
            Run("left-drag-out-and-back-clicks", Down(0, true, true), Drag(0, false), Drag(0, true),
                Up(0, true, true, true));
            Run("left-two-complete-clicks", Down(0, true, true), Up(0, true, true, true),
                Down(0, true, true), Up(0, true, true, true));

            foreach (int button in new[] { 1, 2 })
            {
                string name = button == 1 ? "right" : "middle";
                Run(name + "-complete-click-ignored", Down(button, true, false), Up(button, true, false, false));
                Run(name + "-release-without-press", Up(button, true, false, false));
                Run(name + "-press-left-release-ignored", Down(button, true, false), Up(0, true, false, false));
                Run("left-held-" + name + "-release-inside-keeps-left", Down(0, true, true),
                    Up(button, true, false, false), Up(0, true, true, true));
                Run("left-held-" + name + "-release-outside-keeps-left", Down(0, true, true),
                    Up(button, false, false, false), Up(0, true, true, true));
                Run("left-held-" + name + "-complete-click-keeps-left", Down(0, true, true),
                    Down(button, true, false), Up(button, true, false, false), Up(0, true, true, true));
                Run(name + "-held-left-complete-click", Down(button, true, false), Down(0, true, true),
                    Up(0, true, true, true), Up(button, true, false, false));
                Run(name + "-drag-never-arms-left", Down(button, true, false), Drag(button, false),
                    Up(button, true, false, false), Up(0, true, false, false));
            }
            Run("right-press-middle-release-ignored", Down(1, true, false), Up(2, true, false, false));
            Run("middle-press-right-release-ignored", Down(2, true, false), Up(1, true, false, false));
            Console.WriteLine("UI_SKIN_BUTTON cases=" + cases + " checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
