// 统一界面主题（用户需求 2026-10-27 第④项：联机大厅、最终结算与 ESC 设置界面统一并重新设计）。
//
// 「黄铜与暗紫」：取自本 Mod 最有挺进地牢味道的那套提示横幅（img/提示精灵图.png，`UiSkin` 里的
// 黄铜子弹人 + 齿轮 + 暗紫横条 + 奶白字），把它推广成整套界面语言——暗紫底面、黄铜描边与主按钮、
// 奶白正文；红色（与原版红心同调）只表示失败/危险/离线，薄荷绿只表示「已准备/成功」，
// 天蓝（与原版空白弹同调）表示中性信息。dfGUI 大厅与 IMGUI 结算/联机面板读同一组令牌，
// 槽位色仍只有 `SlotColor` 一个来源。
//
// IMGUI 助手只给 Texture2D.whiteTexture 着色画矩形；文字样式按（字号, 对齐, 粗细）缓存，
// 绘制时只改颜色，每帧不分配。面板皮肤（GUISkin）与它用的几张 3x3 九宫格贴图整个进程只建一次。
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    internal enum UiButtonKind { Primary, Secondary, Danger }

    internal static class UiTheme
    {
        // 底色，由深到浅。
        internal static readonly Color32 Backdrop = new Color32(12, 10, 17, 255);
        internal static readonly Color32 Band = new Color32(19, 15, 26, 255);
        internal static readonly Color32 Surface = new Color32(26, 20, 35, 255);
        internal static readonly Color32 SurfaceRaised = new Color32(35, 27, 47, 255);
        internal static readonly Color32 SurfaceHover = new Color32(48, 37, 63, 255);
        internal static readonly Color32 Line = new Color32(56, 44, 70, 255);
        internal static readonly Color32 Border = new Color32(98, 78, 58, 255);
        internal static readonly Color32 Shadow = new Color32(0, 0, 0, 140);
        // 文字。
        internal static readonly Color32 Ink = new Color32(243, 234, 214, 255);
        internal static readonly Color32 Muted = new Color32(178, 165, 184, 255);
        internal static readonly Color32 Faint = new Color32(122, 110, 132, 255);
        // 黄铜：主按钮、选中、描边与标题装饰。
        internal static readonly Color32 Brass = new Color32(222, 176, 92, 255);
        internal static readonly Color32 BrassBright = new Color32(247, 214, 140, 255);
        internal static readonly Color32 BrassDeep = new Color32(104, 74, 38, 255);
        internal static readonly Color32 BrassHover = new Color32(134, 97, 50, 255);
        internal static readonly Color32 BrassPressed = new Color32(78, 55, 28, 255);
        internal static readonly Color32 Copper = new Color32(178, 108, 62, 255);
        // 语义色。
        internal static readonly Color32 Crimson = new Color32(216, 84, 84, 255);
        internal static readonly Color32 CrimsonDeep = new Color32(92, 34, 40, 255);
        internal static readonly Color32 Mint = new Color32(126, 206, 150, 255);
        internal static readonly Color32 Sky = new Color32(122, 170, 224, 255);
        internal static readonly Color32 Disabled = new Color32(44, 37, 52, 255);

        internal static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        // ---------- IMGUI 基本图元 ----------

        internal static void Fill(Rect rect, Color color)
        {
            if (rect.width <= 0f || rect.height <= 0f) return;
            Color before = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = before;
        }

        internal static void Frame(Rect rect, Color color, float thickness)
        {
            float t = Mathf.Max(1f, thickness);
            Fill(new Rect(rect.x, rect.y, rect.width, t), color);
            Fill(new Rect(rect.x, rect.yMax - t, rect.width, t), color);
            Fill(new Rect(rect.x, rect.y + t, t, rect.height - 2f * t), color);
            Fill(new Rect(rect.xMax - t, rect.y + t, t, rect.height - 2f * t), color);
        }

        // 像素风卡片：投影 + 底色 + 外描边 + 内侧一圈暗线（双线框，与提示横幅的上下双线同语汇）
        // + 四角黄铜铆钉。`unit` 是一个"像素"的屏幕尺寸。
        internal static void Panel(Rect rect, Color fill, Color border, float scale)
        {
            Panel(rect, fill, border, scale, 1f);
        }

        internal static void Panel(Rect rect, Color fill, Color border, float scale, float alpha)
        {
            float a = Mathf.Clamp01(alpha);
            if (a <= 0f) return;
            float unit = Mathf.Max(1f, Mathf.Round(scale));
            Color shadowCol = Shadow;
            shadowCol.a *= a;
            Color fillCol = fill;
            fillCol.a *= a;
            Color borderCol = border;
            borderCol.a *= a;
            Fill(new Rect(rect.x + 3f * unit, rect.y + 4f * unit, rect.width, rect.height), shadowCol);
            Fill(rect, fillCol);
            Frame(rect, borderCol, unit);
            Frame(new Rect(rect.x + 2f * unit, rect.y + 2f * unit, rect.width - 4f * unit, rect.height - 4f * unit),
                WithAlpha(Backdrop, 0.55f * a), unit);
            float rivet = 3f * unit;
            Fill(new Rect(rect.x, rect.y, rivet, rivet), borderCol);
            Fill(new Rect(rect.xMax - rivet, rect.y, rivet, rivet), borderCol);
            Fill(new Rect(rect.x, rect.yMax - rivet, rivet, rivet), borderCol);
            Fill(new Rect(rect.xMax - rivet, rect.yMax - rivet, rivet, rivet), borderCol);
        }

        // 竖直渐变底：用若干条横带近似（不建贴图），条数固定，开销与分辨率无关。
        internal static void VerticalGradient(Rect rect, Color top, Color bottom, int bands)
        {
            int count = Mathf.Max(2, bands);
            float step = rect.height / count;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)(count - 1);
                Fill(new Rect(rect.x, rect.y + i * step, rect.width, Mathf.Ceil(step) + 1f), Color.Lerp(top, bottom, t));
            }
        }

        // 标题两侧的黄铜饰线：一段实线 + 一枚菱形铆钉，像素对齐。
        internal static void Ornament(Rect line, Color color, float scale)
        {
            float unit = Mathf.Max(1f, Mathf.Round(scale));
            float y = Mathf.Round(line.y + line.height / 2f - unit / 2f);
            Fill(new Rect(line.x, y, line.width, unit), color);
            float cx = Mathf.Round(line.xMax - 3f * unit);
            Fill(new Rect(cx - unit, y - 2f * unit, 3f * unit, 5f * unit), color);
            Fill(new Rect(cx - 2f * unit, y - unit, 5f * unit, 3f * unit), color);
        }

        // ---------- 文字 ----------

        private static readonly Dictionary<int, GUIStyle> textStyles = new Dictionary<int, GUIStyle>();

        internal static GUIStyle Text(int pixels, TextAnchor anchor, bool bold)
        {
            int size = Mathf.Clamp(pixels, 8, 96);
            int key = size * 64 + (int)anchor * 2 + (bold ? 1 : 0);
            GUIStyle style;
            if (!textStyles.TryGetValue(key, out style) || style == null)
            {
                style = new GUIStyle(GUI.skin.label);
                style.fontSize = size;
                style.alignment = anchor;
                style.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
                style.wordWrap = false;
                style.clipping = TextClipping.Clip;
                style.richText = false;
                style.padding = new RectOffset(0, 0, 0, 0);
                style.margin = new RectOffset(0, 0, 0, 0);
                textStyles[key] = style;
            }
            return style;
        }

        internal static void Label(Rect rect, string text, int pixels, Color color, TextAnchor anchor, bool bold)
        {
            if (string.IsNullOrEmpty(text)) return;
            GUIStyle style = Text(pixels, anchor, bold);
            style.normal.textColor = color;
            GUI.Label(rect, text, style);
        }

        // 带 1 像素黑色投影的标题字（像素游戏里浅色字压在亮背景上也读得清）。
        internal static void ShadowedLabel(Rect rect, string text, int pixels, Color color, TextAnchor anchor,
            bool bold, float scale)
        {
            ShadowedLabel(rect, text, pixels, color, anchor, bold, scale, 1f);
        }

        internal static void ShadowedLabel(Rect rect, string text, int pixels, Color color, TextAnchor anchor,
            bool bold, float scale, float alpha)
        {
            float a = Mathf.Clamp01(alpha);
            if (a <= 0f) return;
            float unit = Mathf.Max(1f, Mathf.Round(scale));
            Label(new Rect(rect.x + unit, rect.y + unit, rect.width, rect.height), text, pixels,
                WithAlpha(Backdrop, 0.9f * a), anchor, bold);
            Label(rect, text, pixels, WithAlpha(color, color.a * a), anchor, bold);
        }

        // 小标签（"P1"、"你"、"离线"）：实心底 + 居中粗体字。
        internal static void Chip(Rect rect, string text, int pixels, Color fill, Color ink)
        {
            Fill(rect, fill);
            Label(rect, text, pixels, ink, TextAnchor.MiddleCenter, true);
        }

        // ---------- 按钮 ----------

        // 自绘底色/描边/文字，交互交给一枚透明 GUI.Button（保留 IMGUI 的点击与热控件语义）。
        internal static bool Button(Rect rect, string text, int pixels, bool enabled, UiButtonKind kind)
        {
            Event current = Event.current;
            bool hover = enabled && current != null && rect.Contains(current.mousePosition);
            bool pressed = hover && current != null && current.type == EventType.MouseDown;
            Color fill, edge, ink;
            if (!enabled)
            {
                fill = Disabled; edge = Line; ink = Faint;
            }
            else if (kind == UiButtonKind.Danger)
            {
                fill = hover ? new Color32(122, 46, 52, 255) : CrimsonDeep;
                edge = Crimson; ink = Ink;
            }
            else if (kind == UiButtonKind.Secondary)
            {
                fill = hover ? SurfaceHover : SurfaceRaised;
                edge = hover ? Brass : Border; ink = Ink;
            }
            else
            {
                fill = pressed ? BrassPressed : hover ? BrassHover : BrassDeep;
                edge = hover ? BrassBright : Brass; ink = hover ? (Color)BrassBright : (Color)Ink;
            }
            float unit = Mathf.Max(1f, Mathf.Round(rect.height / 40f));
            Fill(new Rect(rect.x, rect.y + 2f * unit, rect.width, rect.height), Shadow);
            Fill(rect, fill);
            Frame(rect, edge, unit);
            if (enabled && kind == UiButtonKind.Primary)
                Fill(new Rect(rect.x + unit, rect.y + unit, rect.width - 2f * unit, unit), WithAlpha(BrassBright, 0.35f));
            Label(rect, text, pixels, ink, TextAnchor.MiddleCenter, true);
            bool wasEnabled = GUI.enabled;
            GUI.enabled = wasEnabled && enabled;
            bool clicked = GUI.Button(rect, GUIContent.none, GUIStyle.none);
            GUI.enabled = wasEnabled;
            return clicked;
        }

        // ---------- 联机面板皮肤（GUILayout） ----------

        private static GUISkin panelSkin;
        private static readonly List<Texture2D> skinTextures = new List<Texture2D>();
        // 面板里的两种额外样式：危险操作按钮（停止主机/离开）与分节标题。PanelSkin() 建好后才可用。
        internal static GUIStyle PanelDangerButton, PanelHeader;

        private static Texture2D NineSlice(Color32 fill, Color32 border)
        {
            Texture2D texture = new Texture2D(3, 3, TextureFormat.ARGB32, false);
            texture.hideFlags = HideFlags.HideAndDontSave;
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            Color32[] pixels = new Color32[9];
            for (int i = 0; i < 9; i++) pixels[i] = i == 4 ? fill : border;
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            skinTextures.Add(texture);
            return texture;
        }

        private static void Paint(GUIStyleState state, Texture2D background, Color text)
        {
            state.background = background;
            state.textColor = text;
        }

        // 只能在 OnGUI 内调用（GUI.skin 只在那里可读）。克隆当前皮肤后改色，原皮肤不动。
        internal static GUISkin PanelSkin()
        {
            if (panelSkin != null) return panelSkin;
            GUISkin skin = Object.Instantiate(GUI.skin);
            skin.hideFlags = HideFlags.HideAndDontSave;
            Texture2D window = NineSlice(Surface, Brass);
            Texture2D box = NineSlice(Band, Line);
            Texture2D button = NineSlice(BrassDeep, Brass);
            Texture2D buttonHover = NineSlice(BrassHover, BrassBright);
            Texture2D buttonActive = NineSlice(BrassPressed, BrassBright);
            Texture2D field = NineSlice(Backdrop, Border);
            Texture2D fieldFocus = NineSlice(Backdrop, Brass);
            Texture2D track = NineSlice(Band, Band);
            Texture2D thumb = NineSlice(Border, Border);
            RectOffset one = new RectOffset(1, 1, 1, 1);

            skin.window.border = one;
            Paint(skin.window.normal, window, BrassBright);
            Paint(skin.window.onNormal, window, BrassBright);
            Paint(skin.window.focused, window, BrassBright);
            Paint(skin.window.onFocused, window, BrassBright);
            skin.window.fontSize = 14;
            skin.window.fontStyle = FontStyle.Bold;
            skin.window.alignment = TextAnchor.UpperLeft;
            skin.window.padding = new RectOffset(12, 12, 32, 10);
            skin.window.contentOffset = new Vector2(12f, -24f);

            skin.box.border = one;
            Paint(skin.box.normal, box, Muted);

            skin.label.normal.textColor = Ink;
            skin.label.fontSize = 13;

            skin.button.border = one;
            Paint(skin.button.normal, button, Ink);
            Paint(skin.button.hover, buttonHover, BrassBright);
            Paint(skin.button.active, buttonActive, BrassBright);
            Paint(skin.button.focused, button, Ink);
            Paint(skin.button.onNormal, buttonActive, BrassBright);
            Paint(skin.button.onHover, buttonHover, BrassBright);
            Paint(skin.button.onActive, buttonActive, BrassBright);
            skin.button.fontSize = 13;
            skin.button.fontStyle = FontStyle.Bold;

            // F9 使用完整一行的像素描边；选中状态还由调用者的 ASCII 前缀明确标出。
            skin.toggle.border = one;
            skin.toggle.padding = new RectOffset(10, 8, 4, 4);
            skin.toggle.contentOffset = Vector2.zero;
            skin.toggle.alignment = TextAnchor.MiddleLeft;
            skin.toggle.fixedWidth = 0f;
            skin.toggle.fixedHeight = 26f;
            skin.toggle.stretchWidth = true;
            skin.toggle.fontSize = 13;
            Paint(skin.toggle.normal, field, Ink);
            Paint(skin.toggle.hover, fieldFocus, BrassBright);
            Paint(skin.toggle.focused, fieldFocus, BrassBright);
            Paint(skin.toggle.active, box, Ink);
            Paint(skin.toggle.onNormal, button, BrassBright);
            Paint(skin.toggle.onHover, buttonHover, BrassBright);
            Paint(skin.toggle.onFocused, buttonHover, BrassBright);
            Paint(skin.toggle.onActive, buttonActive, BrassBright);

            skin.textField.border = one;
            Paint(skin.textField.normal, field, Ink);
            Paint(skin.textField.hover, field, Ink);
            Paint(skin.textField.focused, fieldFocus, Ink);
            Paint(skin.textField.onNormal, field, Ink);
            Paint(skin.textField.onFocused, fieldFocus, Ink);
            skin.textArea.border = one;
            Paint(skin.textArea.normal, field, Ink);
            Paint(skin.textArea.focused, fieldFocus, Ink);

            skin.verticalScrollbar.border = one;
            Paint(skin.verticalScrollbar.normal, track, Ink);
            skin.verticalScrollbar.fixedWidth = 8f;
            skin.verticalScrollbarThumb.border = one;
            Paint(skin.verticalScrollbarThumb.normal, thumb, Ink);
            skin.verticalScrollbarThumb.fixedWidth = 8f;
            skin.horizontalScrollbar.border = one;
            Paint(skin.horizontalScrollbar.normal, track, Ink);
            skin.horizontalScrollbar.fixedHeight = 8f;
            skin.horizontalScrollbarThumb.border = one;
            Paint(skin.horizontalScrollbarThumb.normal, thumb, Ink);
            skin.horizontalScrollbarThumb.fixedHeight = 8f;

            PanelDangerButton = new GUIStyle(skin.button);
            Texture2D danger = NineSlice(CrimsonDeep, Crimson);
            Texture2D dangerHover = NineSlice(new Color32(122, 46, 52, 255), Crimson);
            Paint(PanelDangerButton.normal, danger, Ink);
            Paint(PanelDangerButton.focused, danger, Ink);
            Paint(PanelDangerButton.hover, dangerHover, Ink);
            Paint(PanelDangerButton.active, danger, Crimson);
            PanelHeader = new GUIStyle(skin.label);
            PanelHeader.fontSize = 13;
            PanelHeader.fontStyle = FontStyle.Bold;
            PanelHeader.normal.textColor = BrassBright;
            PanelHeader.margin = new RectOffset(4, 4, 8, 2);
            panelSkin = skin;
            return panelSkin;
        }
    }
}
