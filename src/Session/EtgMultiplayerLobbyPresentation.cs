using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    // dfButton merges bitmap glyphs into the background atlas buffer. These
    // buttons have a separate fill atlas, so text needs its own material.
    public sealed class LobbyMenuButton : dfButton, IDFMultiRender
    {
        private dfRenderData glyphs;
        private dfList<dfRenderData> lobbyBuffers = dfList<dfRenderData>.Obtain();

        public new dfList<dfRenderData> RenderMultiple()
        {
            bool rebuild = isControlInvalidated || glyphs == null;
            string caption = text;
            dfList<dfRenderData> backgrounds;
            text = "";
            try { backgrounds = base.RenderMultiple(); }
            finally { text = caption; }
            lobbyBuffers.Clear();
            if (backgrounds != null)
                foreach (dfRenderData data in backgrounds) lobbyBuffers.Add(data);
            if (string.IsNullOrEmpty(caption) || Font == null || !Font.IsValid) return lobbyBuffers;
            if (glyphs == null) glyphs = dfRenderData.Obtain();
            if (rebuild)
            {
                glyphs.Clear();
                glyphs.Material = Font.Material;
                using (dfFontRendererBase renderer = Font.ObtainRenderer())
                {
                    float units = PixelsToUnits();
                    renderer.TextScale = TextScale;
                    renderer.PixelRatio = units;
                    renderer.MaxSize = Size - new Vector2(Padding.horizontal, Padding.vertical);
                    renderer.TextAlign = TextAlignment;
                    renderer.ProcessMarkup = renderer.WordWrap = false;
                    renderer.DefaultColor = !IsEnabled ? DisabledTextColor
                        : state == ButtonState.Pressed ? PressedTextColor
                        : HasFocus ? FocusTextColor : ContainsMouse ? HoverTextColor : TextColor;
                    renderer.Opacity = CalculateOpacity();
                    float textHeight = renderer.MeasureString(caption).y;
                    float y = Mathf.Max(Padding.top, (Height - textHeight) * 0.5f);
                    renderer.VectorOffset = (Pivot.TransformToUpperLeft(Size)
                        + new Vector3(Padding.left, -y, 0)) * units;
                    renderer.Render(caption, glyphs);
                }
            }
            glyphs.Transform = transform.localToWorldMatrix;
            lobbyBuffers.Add(glyphs);
            return lobbyBuffers;
        }

        public override void OnDestroy()
        {
            if (glyphs != null) glyphs.Release();
            glyphs = null;
            if (lobbyBuffers != null) lobbyBuffers.Release();
            lobbyBuffers = null;
            base.OnDestroy();
        }
    }

    internal sealed class LobbyChromePresentation
    {
        private readonly EtgMultiplayer.EtgMultiplayerPlugin.LobbyChromePort host;

        internal LobbyChromePresentation(EtgMultiplayer.EtgMultiplayerPlugin.LobbyChromePort host) { this.host = host; }

        // 联机大厅与结算页、ESC 设置同一套主题「黄铜与暗紫」（src/EtgMultiplayerUiTheme.cs）。
        // 下面四个名字别处在用，保持原名、改成主题令牌的别名：LobbyGreen 原来表示「自己 / 选中」，
        // 现在就是亮黄铜；只有「已准备 / 成功」才用薄荷绿（LobbyMint），重连保留用天蓝（LobbySky），
        // 未准备等低强调状态用 Faint。
        internal static readonly Color32 LobbyInk = UiTheme.Ink;
        internal static readonly Color32 LobbyMuted = UiTheme.Muted;
        internal static readonly Color32 LobbyGreen = UiTheme.BrassBright;
        internal static readonly Color32 LobbyCoral = UiTheme.Crimson;
        private static readonly Color32 LobbyMint = UiTheme.Mint;
        internal static readonly Color32 LobbySky = UiTheme.Sky;
        private static readonly Color32 LobbyFaint = UiTheme.Faint;
        // 主题里没有的两档危险按钮状态色（与 UiTheme.Button 的悬停色同值），按规定在本文件自己定义。
        private static readonly Color32 LobbyDangerHover = new Color32(122, 46, 52, 255);
        private static readonly Color32 LobbyDangerPressed = new Color32(70, 26, 31, 255);
        // 顶栏下沿 / 底栏上沿的黄铜细线：与结算页同一做法（黄铜 55% 压在深紫栏上），这里预混成不透明色
        // （Band 19,15,26 与 Brass 222,176,92 按 0.55 混合 = 130,103,62）。
        private static readonly Color32 LobbyRule = new Color32(130, 103, 62, 255);

        private dfTextureSprite menuHeaderRule, menuSearchRing, menuTopRule, menuBottomRule, menuTitleBar, menuTabRule;
        private dfTextureSprite menuAddressRing, menuRoomNameRing;
        private Frame menuListFrame, menuDetailFrame, menuGateFrame;
        private dfTextureSprite menuBackdrop, menuTopBand, menuBottomBand, menuDivider, menuGate;
        private dfLabel menuSubtitle, menuFieldTitle, menuVisibilityTitle, menuFacts, menuGateCaption;
        private dfButton menuIpTab, menuRoomIdButton;

        internal dfTextureSprite Divider { get { return menuDivider; } }
        internal dfTextureSprite Gate { get { return menuGate; } }
        internal dfLabel FieldTitle { get { return menuFieldTitle; } }
        internal dfLabel VisibilityTitle { get { return menuVisibilityTitle; } }
        internal dfLabel GateCaption { get { return menuGateCaption; } }
        internal dfButton IpTab { get { return menuIpTab; } }
        internal dfButton RoomIdButton { get { return menuRoomIdButton; } }
        internal dfTextureSprite HeaderRule { get { return menuHeaderRule; } }
        internal dfTextureSprite SearchRing { get { return menuSearchRing; } }
        internal Frame ListFrame { get { return menuListFrame; } }
        internal Frame DetailFrame { get { return menuDetailFrame; } }

        // 按钮的五种身份（与结算页同语义）：主操作 = 黄铜、次要 = 抬起的暗紫面、危险 = 绯红；
        // 安静（透明底、悬停才有底色）与页签（当前页签亮黄铜字 + 下划线）；选项被选中 = 黄铜底；行 = 房间列表行。
        internal enum ButtonKind { Primary, Secondary, Danger, Quiet, Tab, TabActive, Selected, Row }

        // 一块带框面板：外层描边色矩形 + 内缩一圈的底色矩形（可再加四颗角铆钉）。
        // 比四条边线少一半控件，且都不可交互。
        internal class Frame
        {
            internal readonly dfTextureSprite Edge, Fill;
            internal readonly dfTextureSprite[] Rivets;

            internal Frame(dfPanel parent, string name, Color32 edge, Color32 fill, bool rivets)
            {
                Edge = LobbyImage(parent, name + "Edge", Texture2D.whiteTexture, edge);
                Fill = LobbyImage(parent, name + "Fill", Texture2D.whiteTexture, fill);
                if (rivets)
                {
                    Rivets = new dfTextureSprite[4];
                    for (int i = 0; i < Rivets.Length; i++)
                        Rivets[i] = LobbyImage(parent, name + "Rivet" + i, Texture2D.whiteTexture, edge);
                }
            }
        }

        internal static void LobbyPlace(dfControl control, float x, float y, float w, float h, float s)
        {
            if (control == null) return;
            control.RelativePosition = new Vector3(x * s, y * s, 0f);
            control.Size = new Vector2(w * s, h * s);
        }

        // 1 个设计像素的线宽取整到整数 GUI 单位：1.5 倍分辨率下边线不会一粗一细。
        internal static float LobbyLine(float s)
        {
            return Mathf.Max(1f, Mathf.Round(s));
        }

        // 直接按 GUI 单位摆放（不再乘缩放），给 1~3 像素的细线与描边用。
        internal static void LobbyPlaceRaw(dfControl control, float x, float y, float w, float h)
        {
            if (control == null) return;
            control.RelativePosition = new Vector3(x, y, 0f);
            control.Size = new Vector2(Mathf.Max(0f, w), Mathf.Max(0f, h));
        }

        // 外框 (x,y,w,h) 为设计坐标：描边 = 1 个设计像素（取整），底色在其内侧。
        internal static void LobbyPlaceFrame(Frame frame, float x, float y, float w, float h, float s)
        {
            if (frame == null) return;
            float unit = LobbyLine(s);
            float px = x * s, py = y * s, pw = w * s, ph = h * s;
            LobbyPlaceRaw(frame.Edge, px, py, pw, ph);
            LobbyPlaceRaw(frame.Fill, px + unit, py + unit, pw - 2f * unit, ph - 2f * unit);
            if (frame.Rivets == null) return;
            float rivet = 3f * unit;
            LobbyPlaceRaw(frame.Rivets[0], px, py, rivet, rivet);
            LobbyPlaceRaw(frame.Rivets[1], px + pw - rivet, py, rivet, rivet);
            LobbyPlaceRaw(frame.Rivets[2], px, py + ph - rivet, rivet, rivet);
            LobbyPlaceRaw(frame.Rivets[3], px + pw - rivet, py + ph - rivet, rivet, rivet);
        }

        internal static void LobbyShowFrame(Frame frame, bool visible)
        {
            if (frame == null) return;
            frame.Edge.IsVisible = visible;
            frame.Fill.IsVisible = visible;
            if (frame.Rivets == null) return;
            foreach (dfTextureSprite rivet in frame.Rivets) rivet.IsVisible = visible;
        }

        internal static void LobbyFrameColors(Frame frame, Color32 edge, Color32 fill)
        {
            if (frame == null) return;
            frame.Edge.Color = edge;
            frame.Fill.Color = fill;
            if (frame.Rivets == null) return;
            foreach (dfTextureSprite rivet in frame.Rivets) rivet.Color = edge;
        }

        // 控件从后到前的叠放顺序：倒序逐个送到最底层，第一个最终在最底。
        private static void LobbySendBack(List<dfControl> backToFront)
        {
            for (int i = backToFront.Count - 1; i >= 0; i--)
                if (backToFront[i] != null) backToFront[i].SendToBack();
        }

        private static void LobbyStackFrame(List<dfControl> stack, Frame frame)
        {
            if (frame == null) return;
            stack.Add(frame.Edge);
            stack.Add(frame.Fill);
            if (frame.Rivets != null)
                foreach (dfTextureSprite rivet in frame.Rivets) stack.Add(rivet);
        }

        // 输入框的 1 像素描边：藏在输入框下面、比它大一圈；聚焦时变黄铜，平时是 Border。
        internal static void LobbySyncRing(dfTextureSprite ring, dfControl box, float s)
        {
            if (ring == null || box == null) return;
            float unit = LobbyLine(s);
            ring.RelativePosition = new Vector3(box.RelativePosition.x - unit, box.RelativePosition.y - unit, 0f);
            ring.Size = new Vector2(box.Size.x + 2f * unit, box.Size.y + 2f * unit);
            ring.IsVisible = box.IsVisible;
            ring.Color = box.HasFocus ? UiTheme.Brass : UiTheme.Border;
        }

        // 只管字号与排版，不动颜色（颜色由数据驱动的调用处自己定，避免被后一次排版冲掉）。
        internal static void LobbyLabelMetrics(dfLabel label, float pixels)
        {
            label.TextScaleMode = dfTextScaleMode.None;
            label.TextScale = LobbyMetrics.LobbyTextScale(pixels, label.Font == null ? 16 : label.Font.FontSize, LobbyPixelsPerUnit(label));
            label.Shadow = false;
            label.WordWrap = false;
            label.AutoSize = false;
            label.IsInteractive = label.CanFocus = false;
            label.ProcessMarkup = false;
        }

        // 本控件所在 GUIManager 的「屏幕像素 / 虚拟单位」（LobbyMetrics.LobbyTextScale 的输入）；拿不到时为 0，不抬字号。
        internal static float LobbyPixelsPerUnit(dfControl control)
        {
            dfGUIManager manager = control == null ? null : control.GUIManager;
            if (manager == null) return 0f;
            return LobbyMetrics.LobbyScreenScale(1f, manager.GetScreenSize().y, Screen.height);
        }

        internal static void LobbyLabelStyle(dfLabel label, float pixels)
        {
            LobbyLabelMetrics(label, pixels);
            label.Color = LobbyInk;
        }

        // 分节标题（房间详情 / 房间名称 / IP 直连 / 队伍）：亮黄铜。
        internal static void LobbyHeading(dfLabel label, float pixels)
        {
            LobbyLabelStyle(label, pixels);
            label.Color = UiTheme.BrassBright;
        }

        // 直接压在场景画面上的字没有底板：给一圈 1 像素深色描影，免得被亮背景吃掉。
        private static void LobbyLabelShadow(dfLabel label)
        {
            label.Shadow = true;
            label.ShadowColor = UiTheme.Backdrop;
            label.ShadowOffset = new Vector2(1f, -1f);
        }

        internal static string FitLobbyLabel(dfLabel label, string value)
        {
            string text = SteamRoomText.Clean(value, 96);
            label.Tooltip = text;
            if (text.Length == 0) return "";
            if (label.Font == null || !label.Font.IsValid) return SteamRoster.FitDisplayWidth(text, 20);
            using (dfFontRendererBase renderer = label.Font.ObtainRenderer())
            {
                renderer.TextScale = label.TextScale;
                renderer.PixelRatio = 1f;
                renderer.MaxSize = new Vector2(100000f, 100000f);
                renderer.ProcessMarkup = renderer.WordWrap = false;
                float[] widths = renderer.GetCharacterWidths(text);
                float measured = 0f;
                foreach (float width in widths) measured += width;
                if (measured <= label.Width) return text;
                float dots = 0f;
                foreach (float width in renderer.GetCharacterWidths("...")) dots += width;
                int keep = text.Length;
                while (keep > 0 && measured + dots > label.Width) measured -= widths[--keep];
                return text.Substring(0, keep) + "...";
            }
        }

        internal enum CheckState { Unchecked, Checked, Pending }

        // 选项只在这里写状态。图标缺失、字库无特殊符号或控件只读时仍能读出原值。
        internal void SetLobbyCheck(dfButton button, CheckState state, string caption, bool enabled)
        {
            bool on = state == CheckState.Checked;
            bool waiting = state == CheckState.Pending;
            button.IsEnabled = enabled && !waiting;
            button.Text = (waiting ? "[?] " : on ? "[x] " : "[ ] ") + caption;
            LobbyActionStyle(button, on ? ButtonKind.Selected : ButtonKind.Secondary,
                waiting ? null : on ? "browser_check_on" : "browser_check_off", true);
            button.TextAlignment = TextAlignment.Left;
            button.DisabledTextColor = waiting ? LobbySky : on ? UiTheme.Brass : LobbyMuted;
        }

        internal void SetLobbySegment(dfButton button, bool active, string caption, bool enabled, bool tab)
        {
            button.IsEnabled = enabled;
            button.Text = caption;
            LobbyActionStyle(button, tab ? (active ? ButtonKind.TabActive : ButtonKind.Tab)
                : (active ? ButtonKind.Selected : ButtonKind.Secondary));
            dfTextureSprite line = button.Find<dfTextureSprite>("EtgmTabLine");
            if (line == null)
            {
                line = button.AddControl<dfTextureSprite>();
                line.name = "EtgmTabLine";
                line.Pivot = dfPivotPoint.TopLeft;
                line.Texture = Texture2D.whiteTexture;
                line.IsInteractive = line.CanFocus = false;
            }
            float thickness = Mathf.Max(2f, Mathf.Round(3f * host.Scale(host.Menu.Size)));
            line.Color = line.DisabledColor = enabled ? UiTheme.Brass : UiTheme.Copper;
            LobbyPlaceRaw(line, 0, button.Height - thickness, button.Width, thickness);
            line.IsVisible = active;
        }

        internal void SetVisibilitySegments(bool enabled)
        {
            // Sockets 创建前可改选公开，但已创建的好友房不能转为公开。
            bool canSelectPublic = enabled && host.Sockets
                && (host.IsCreate || host.Visibility == SteamRoomVisibility.Public);
            SetLobbySegment(host.Public, host.Visibility == SteamRoomVisibility.Public,
                host.Text("PUBLIC", "公开"), canSelectPublic, false);
            SetLobbySegment(host.Friends, host.Visibility == SteamRoomVisibility.Friends,
                host.Text("FRIENDS ONLY", "仅好友可见"), enabled, false);
        }

        private void LobbyButtonIcon(dfButton button, string sprite, bool browser, bool iconOnly)
        {
            dfTextureSprite icon = button.Find<dfTextureSprite>("EtgmActionIcon");
            if (icon == null)
            {
                icon = button.AddControl<dfTextureSprite>();
                icon.name = "EtgmActionIcon";
                icon.Pivot = dfPivotPoint.TopLeft;
                icon.IsInteractive = icon.CanFocus = false;
            }
            icon.Texture = host.Sprite(sprite, browser);
            icon.IsVisible = icon.Texture != null;
            if (icon.Texture == null) return;
            icon.Color = Color.white;
            icon.DisabledColor = new Color32(196, 186, 196, 255);
            float s = host.Scale(host.Menu.Size);
            float size = Mathf.Min(24f * s, button.Height - 10f * s);
            float inset = 12f * s;
            LobbyPlaceRaw(icon, iconOnly ? (button.Width - size) / 2f : inset,
                (button.Height - size) / 2f, size, size);
            if (iconOnly) button.Text = "";
            else button.Padding = new RectOffset(Mathf.RoundToInt(inset + size + 8f * s),
                Mathf.RoundToInt(inset), 0, 0);
        }

        internal void LobbyActionStyle(dfButton button, ButtonKind kind,
            string sprite = null, bool browser = false, bool iconOnly = false)
        {
            LobbyButtonStyle(button, host.Address.Atlas, "input-fill", kind);
            if (sprite != null) LobbyButtonIcon(button, sprite, browser, iconOnly);
            else
            {
                dfTextureSprite icon = button.Find<dfTextureSprite>("EtgmActionIcon");
                if (icon != null) icon.IsVisible = false;
            }
        }

        internal static void LobbyButtonStyle(dfButton button, dfAtlas atlas, string fill, ButtonKind kind)
        {
            button.Atlas = atlas;
            button.BackgroundSprite = button.HoverSprite = button.PressedSprite
                = button.FocusSprite = button.DisabledSprite = fill;
            Color32 normal, hover, pressed;
            Color32 ink = LobbyInk, hoverInk = LobbyInk;
            switch (kind)
            {
                case ButtonKind.Secondary:
                    normal = UiTheme.SurfaceRaised; hover = UiTheme.SurfaceHover; pressed = UiTheme.Surface;
                    hoverInk = UiTheme.BrassBright;
                    break;
                case ButtonKind.Danger:
                    normal = UiTheme.CrimsonDeep; hover = LobbyDangerHover; pressed = LobbyDangerPressed;
                    break;
                case ButtonKind.Quiet:
                    normal = Color.clear; hover = UiTheme.SurfaceHover; pressed = UiTheme.SurfaceRaised;
                    hoverInk = UiTheme.BrassBright;
                    break;
                case ButtonKind.Tab:
                    normal = Color.clear; hover = UiTheme.SurfaceHover; pressed = UiTheme.SurfaceRaised;
                    ink = LobbyMuted;
                    break;
                case ButtonKind.TabActive:
                    normal = Color.clear; hover = UiTheme.SurfaceHover; pressed = UiTheme.SurfaceRaised;
                    ink = hoverInk = UiTheme.BrassBright;
                    break;
                case ButtonKind.Selected:
                    normal = UiTheme.BrassDeep; hover = UiTheme.BrassHover; pressed = UiTheme.BrassPressed;
                    ink = hoverInk = UiTheme.BrassBright;
                    break;
                case ButtonKind.Row:
                    normal = UiTheme.Surface; hover = UiTheme.SurfaceHover; pressed = UiTheme.SurfaceRaised;
                    break;
                default:
                    normal = UiTheme.BrassDeep; hover = UiTheme.BrassHover; pressed = UiTheme.BrassPressed;
                    hoverInk = UiTheme.BrassBright;
                    break;
            }
            button.NormalBackgroundColor = normal;
            button.HoverBackgroundColor = button.FocusBackgroundColor = hover;
            button.PressedBackgroundColor = pressed;
            button.DisabledColor = kind == ButtonKind.Selected ? UiTheme.BrassPressed : UiTheme.Disabled;
            button.TextColor = ink;
            button.HoverTextColor = button.FocusTextColor = button.PressedTextColor = hoverInk;
            button.DisabledTextColor = kind == ButtonKind.Selected ? UiTheme.Brass : LobbyFaint;
            button.TextScaleMode = dfTextScaleMode.None;
            button.TextScale = LobbyMetrics.LobbyTextScale(18f, button.Font == null ? 16 : button.Font.FontSize, LobbyPixelsPerUnit(button));
            button.Padding = new RectOffset(12, 12, 0, 0);
            button.TextAlignment = TextAlignment.Center;
            button.VerticalAlignment = dfVerticalAlignment.Middle;
            button.Shadow = false;
        }

        // 输入框：深底（Backdrop）、奶白字、亮黄铜光标、黄铜色选区；1 像素描边由 LobbySyncRing 另画。
        internal static void LobbyInputStyle(dfTextbox box)
        {
            if (box == null) return;
            box.Color = UiTheme.Backdrop;
            box.TextColor = LobbyInk;
            box.CursorColor = UiTheme.BrassBright;
            box.SelectionBackgroundColor = new Color32(UiTheme.BrassHover.r, UiTheme.BrassHover.g,
                UiTheme.BrassHover.b, 200);
        }

        internal static dfTextureSprite LobbyImage(dfPanel parent, string name, Texture texture, Color color)
        {
            dfTextureSprite image = parent.AddControl<dfTextureSprite>();
            image.name = name;
            image.Texture = texture;
            image.Color = color;
            image.Pivot = dfPivotPoint.TopLeft;
            image.IsInteractive = image.CanFocus = false;
            return image;
        }

        private void EnsureBuilt()
        {
            if (menuBackdrop != null) return;
            menuBackdrop = LobbyImage(host.Menu, "EtgmDecorBackground", Texture2D.whiteTexture, UiTheme.Surface);
            menuTopBand = LobbyImage(host.Menu, "EtgmDecorTop", Texture2D.whiteTexture, UiTheme.Band);
            menuBottomBand = LobbyImage(host.Menu, "EtgmDecorBottom", Texture2D.whiteTexture, UiTheme.Band);
            menuTopRule = LobbyImage(host.Menu, "EtgmDecorTopRule", Texture2D.whiteTexture, LobbyRule);
            menuBottomRule = LobbyImage(host.Menu, "EtgmDecorBottomRule", Texture2D.whiteTexture, LobbyRule);
            menuTitleBar = LobbyImage(host.Menu, "EtgmDecorTitleBar", Texture2D.whiteTexture, UiTheme.Brass);
            menuDivider = LobbyImage(host.Menu, "EtgmDecorDivider", Texture2D.whiteTexture, UiTheme.Border);
            menuTabRule = LobbyImage(host.Menu, "EtgmDecorTabRule", Texture2D.whiteTexture, UiTheme.Line);
            menuGateFrame = host.Frame("EtgmDecorGateFrame", UiTheme.Border, UiTheme.Band, true);
            menuListFrame = host.Frame("EtgmDecorListFrame", UiTheme.Border, UiTheme.Band, true);
            menuDetailFrame = host.Frame("EtgmDecorDetailFrame", UiTheme.Border, UiTheme.Band, true);
            menuHeaderRule = LobbyImage(host.Menu, "EtgmDecorHeaderRule", Texture2D.whiteTexture, UiTheme.Line);
            menuSearchRing = LobbyImage(host.Menu, "EtgmDecorSearchRing", Texture2D.whiteTexture, UiTheme.Border);
            menuAddressRing = LobbyImage(host.Menu, "EtgmDecorAddressRing", Texture2D.whiteTexture, UiTheme.Border);
            menuRoomNameRing = LobbyImage(host.Menu, "EtgmDecorRoomNameRing", Texture2D.whiteTexture, UiTheme.Border);
            menuGate = LobbyImage(host.Menu, "EtgmDecorGate", host.Sprite("gate_0", false), Color.white);
            // 全部装饰都压在所有控件之下；先后顺序 = 页底 → 栏 → 黄铜线 → 面板 → 描边。
            List<dfControl> back = new List<dfControl> { menuBackdrop, menuTopBand, menuBottomBand,
                menuTopRule, menuBottomRule, menuTitleBar, menuTabRule };
            LobbyStackFrame(back, host.RuleCard);
            back.Add(menuDivider);
            LobbyStackFrame(back, menuGateFrame);
            LobbyStackFrame(back, menuListFrame);
            LobbyStackFrame(back, menuDetailFrame);
            back.Add(menuHeaderRule);
            back.Add(menuSearchRing);
            back.Add(menuAddressRing);
            back.Add(menuRoomNameRing);
            LobbySendBack(back);
            menuSubtitle = host.Label("EtgmPageSubtitle");
            menuFieldTitle = host.Label("EtgmPageFieldTitle");
            menuVisibilityTitle = host.Label("EtgmPageVisibility");
            menuFacts = host.Label("EtgmPageFacts");
            menuFacts.WordWrap = true;
            menuGateCaption = host.Label("EtgmPageGateCaption");
            menuGateCaption.TextAlignment = TextAlignment.Center;
            menuIpTab = host.CreateDirectTab("EtgmIpTab");
            menuRoomIdButton = host.CreateRoomIdButton("EtgmRoomIdJoin");
        }

        internal void ClearForRebuild()
        {
            menuBackdrop = menuTopBand = menuBottomBand = menuDivider = menuGate = null;
            menuSubtitle = menuFieldTitle = menuVisibilityTitle = menuFacts = menuGateCaption = null;
            menuIpTab = menuRoomIdButton = null;
        }

        private void LayoutLobbyHeader(float w, float screenScale, float s, bool browser, bool choose, bool board)
        {
            bool connecting = host.IsConnecting;
            bool join = connecting || host.IsJoin;
            bool create = host.IsCreate;
            float textWidth = w - (board || browser ? 430f : 248f);
            LobbyPlace(menuTitleBar, LobbyMetrics.LobbyMargin, 16, 4, 58, s);
            LobbyPlace(host.Title, LobbyMetrics.LobbyMargin + LobbyMetrics.LobbyGap, 12, textWidth, 36, s);
            LobbyLabelStyle(host.Title, 28);
            host.Title.Text = board ? host.Text("TEAM ROOM", "组队大厅")
                : create ? host.Text("CREATE ROOM", "创建房间")
                : join ? host.Text("JOIN LAN / ROOM ID", "局域网加入 / 房间号")
                : host.Text("MULTIPLAYER", "联机大厅");
            string linkError = host.LinkProblem;
            bool error = !string.IsNullOrEmpty(linkError);
            bool steam = host.SteamAvailable;
            LobbyPlace(menuSubtitle, LobbyMetrics.LobbyMargin + LobbyMetrics.LobbyGap, 52, textWidth, 26, s);
            LobbyLabelStyle(menuSubtitle, 16);
            menuSubtitle.Color = error ? LobbyCoral : board ? LobbyMint : LobbyMuted;
            menuSubtitle.Text = error ? FitLobbyLabel(menuSubtitle, linkError)
                : connecting ? host.Text("CONNECTING...", "正在连接...")
                : board ? (host.IsClient ? host.Text("CLIENT", "队员") : host.Text("HOST", "房主"))
                    + (host.HasSteamLobby ? host.UsesUdp ? "  /  Steam + LAN" : "  /  Steam" : "  /  LAN")
                : steam ? host.Text("Steam online  /  LAN", "Steam 在线  /  局域网")
                : host.Text("Steam offline  /  LAN available", "Steam 离线  /  可用局域网");
            if (!error) menuSubtitle.Tooltip = "";
            float backWidth = board || browser ? 100 : 152;
            LobbyPlace(host.Back, w - LobbyMetrics.LobbyMargin - backWidth, LobbyMetrics.LobbyTopActionY(screenScale), backWidth, 44, s);
            host.Back.Tooltip = connecting ? host.Text("Cancel", "取消连接") : host.Text("Back", "返回");
            host.Back.Text = host.Back.Tooltip;
            LobbyActionStyle(host.Back, ButtonKind.Quiet);
            if (!choose) host.Back.IsEnabled = true;

            IpTab.IsVisible = menuTabRule.IsVisible = browser || choose;
            if (!IpTab.IsVisible) return;
            LobbyPlaceRaw(menuTabRule, LobbyMetrics.LobbyMargin * s, 142f * s, host.Menu.Width - 2 * LobbyMetrics.LobbyMargin * s, LobbyLine(s));
            LobbyPlace(IpTab, LobbyMetrics.LobbyMargin, 98, 216, LobbyMetrics.LobbyRow, s);
            LobbyPlace(host.Public, LobbyMetrics.LobbyMargin + 224, 98, 216, LobbyMetrics.LobbyRow, s);
            LobbyPlace(host.Friends, LobbyMetrics.LobbyMargin + 448, 98, 216, LobbyMetrics.LobbyRow, s);
            bool lobbyNavigationAvailable = !host.CreatingLobby;
            SetLobbySegment(IpTab, choose, host.Text("HOME", "联机首页"), lobbyNavigationAvailable, true);
            SetLobbySegment(host.Public, browser && !host.FriendDirectory, host.Text("PUBLIC ROOMS", "公开房间"), lobbyNavigationAvailable, true);
            SetLobbySegment(host.Friends, browser && host.FriendDirectory, host.Text("FRIEND ROOMS", "好友房间"), lobbyNavigationAvailable, true);
        }

        internal void LayoutMenuPresentation()
        {
            if (host.Menu == null) return;
            EnsureBuilt();
            Vector2 screen = host.Menu.GUIManager.GetScreenSize();
            float s = host.Scale(screen);
            float w = screen.x / s, h = screen.y / s;
            float screenScale = LobbyMetrics.LobbyScreenScale(s, screen.y, Screen.height);
            LobbyLayout page = new LobbyLayout(w, h);
            float headerRight = LobbyMetrics.LobbyHeaderRight(w, screenScale, host.BadgeWidth);
            host.SetBadgeSlot(LobbyMetrics.LobbyBadgeSlot(w, h, screenScale));
            bool browser = host.IsBrowser;
            bool choose = host.IsChoose;
            bool create = host.IsCreate;
            bool board = host.IsBoard;
            bool join = host.IsJoin || host.IsConnecting;
            host.Menu.RelativePosition = Vector3.zero;
            host.Menu.Size = screen;
            host.Menu.BringToFront();
            float rule = Mathf.Max(1f, Mathf.Round(2f * s));
            LobbyPlace(menuBackdrop, 0, 0, w, h, s);
            LobbyPlace(menuTopBand, 0, 0, w, LobbyMetrics.LobbyHeader, s);
            LobbyPlace(menuBottomBand, 0, h - LobbyMetrics.LobbyFooter, w, LobbyMetrics.LobbyFooter, s);
            LobbyPlaceRaw(menuTopRule, 0, LobbyMetrics.LobbyHeader * s, screen.x, rule);
            LobbyPlaceRaw(menuBottomRule, 0, (h - LobbyMetrics.LobbyFooter) * s, screen.x, rule);
            LayoutLobbyHeader(headerRight, screenScale, s, browser, choose, board);

            bool form = !browser && !board;
            LobbyShowFrame(menuGateFrame, form);
            LobbyShowFrame(menuListFrame, !board);
            LobbyShowFrame(menuDetailFrame, !form);
            menuHeaderRule.IsVisible = RoomIdButton.IsVisible = browser;
            menuDivider.IsVisible = board;
            menuFieldTitle.IsVisible = create || choose || board;
            menuVisibilityTitle.IsVisible = create || choose || board;
            menuFacts.IsVisible = create || choose || host.IsJoin;
            menuGateCaption.IsVisible = !browser;
            menuGate.IsVisible = !board && menuGate.Texture != null;
            if (!browser) menuSearchRing.IsVisible = false;

            // 首页按任务分组，其他页面的确认操作放在底栏右端。
            dfButton primary = browser ? host.BrowserJoin : board ? host.Start
                : create ? host.Create : join ? host.Connect : null;
            if (primary != null)
            {
                LobbyPlace(primary, w - LobbyMetrics.LobbyPrimaryInset, page.FooterY,
                    LobbyMetrics.LobbyPrimaryWidth, LobbyMetrics.LobbyAction, s);
                LobbyActionStyle(primary, ButtonKind.Primary, create ? "browser_create"
                    : browser ? "browser_join" : null, true);
            }
            if (browser)
            {
                RoomIdButton.Text = host.Text("JOIN LAN / ROOM ID", "局域网加入 / 房间号");
                LobbyPlace(RoomIdButton, LobbyMetrics.LobbyMargin, page.FooterY, LobbyMetrics.LobbySecondaryWidth, LobbyMetrics.LobbyAction, s);
                LobbyActionStyle(RoomIdButton, ButtonKind.Secondary);
                host.LayoutBrowser(page, headerRight, screen, s);
                host.UpdateBrowser();
            }
            else if (board) host.LayoutBoard(page, headerRight, screen, s);
            else
            {
                float top = choose ? 158 : LobbyMetrics.LobbyHeader + LobbyMetrics.LobbyGap;
                LobbyPlaceFrame(menuListFrame, LobbyMetrics.LobbyMargin, top, page.LeftWidth, page.Bottom - top, s);
                LobbyPlaceFrame(menuGateFrame, page.RightX, top, page.RightWidth, page.Bottom - top, s);
                if (!choose)
                {
                    float centerY = (top + page.Bottom) * 0.5f;
                    LobbyPlace(menuGate, page.RightX + (page.RightWidth - 256) / 2, centerY - 152, 256, 256, s);
                    LobbyPlace(menuGateCaption, page.RightX, centerY + 124, page.RightWidth, 36, s);
                    menuGateCaption.Text = host.Text("ASSEMBLY FOYER", "集结前厅");
                    LobbyHeading(menuGateCaption, 23);
                }
                LayoutLobbyForm(page, s, choose, create, join);
            }
            LobbySyncRing(menuAddressRing, host.Address, s);
            LobbySyncRing(menuRoomNameRing, host.RoomName, s);
            host.MatchLayer(host.Menu);
        }

        private void LayoutLobbyForm(LobbyLayout page, float s, bool choose, bool create, bool join)
        {
            float x = LobbyMetrics.LobbyMargin * 2, width = page.LeftWidth - 2 * LobbyMetrics.LobbyMargin;
            float half = (width - LobbyMetrics.LobbyGap) / 2;
            bool busy = host.CreatingLobby;
            host.MidRunJoin.IsVisible = choose || create;
            if (choose || create)
            {
                // The failure reason outlives this page. Only replace the progress line from the pending request.
                string createError = host.LobbyCreateError;
                if (!string.IsNullOrEmpty(createError))
                {
                    dfLabel status = choose ? host.Status : host.SteamStatus;
                    string pending = choose ? host.Text("Opening Steam + LAN room...", "正在创建 Steam + 局域网房间...")
                        : host.Text("CREATING ROOM...", "正在创建房间…");
                    if (status.Text == pending) status.Text = createError;
                }
                LobbyPlace(host.MidRunJoin, x, choose ? 402 : 342, half, LobbyMetrics.LobbyRow, s);
                SetLobbyCheck(host.MidRunJoin, host.AllowsMidRunJoin ? CheckState.Checked : CheckState.Unchecked,
                    host.Text("Mid-run join", "允许中途加入"), !busy);
                LobbyPlace(menuFieldTitle, x, choose ? 186 : 132, width, 32, s);
                LobbyHeading(menuFieldTitle, 22);
                LobbyLabelStyle(menuFacts, 17);
                menuFacts.WordWrap = true;
            }
            if (choose)
            {
                menuFieldTitle.Text = host.Text("JOIN A ROOM", "加入房间");
                host.Join.Text = host.Text("JOIN LAN / ROOM ID", "局域网加入 / 房间号");
                host.Join.IsEnabled = host.Host.IsEnabled = host.Back.IsEnabled = !busy;
                LobbyPlace(host.Join, x, 230, width, LobbyMetrics.LobbyAction, s);
                LobbyActionStyle(host.Join, ButtonKind.Primary, "browser_join", true);

                menuVisibilityTitle.Text = host.Text("HOST A ROOM", "创建房间");
                LobbyPlace(menuVisibilityTitle, x, 298, width, 32, s);
                LobbyHeading(menuVisibilityTitle, 22);
                host.Host.Text = busy ? host.Text("CREATING...", "创建中...") : host.Text("QUICK HOST", "快速建房");
                host.Create.Text = host.Text("CUSTOM ROOM", "自定义建房");
                host.Create.IsEnabled = !busy && host.SteamAvailable;
                LobbyPlace(host.Host, x, 338, half, LobbyMetrics.LobbyAction, s);
                LobbyPlace(host.Create, x + half + LobbyMetrics.LobbyGap, 338, half, LobbyMetrics.LobbyAction, s);
                LobbyActionStyle(host.Host, ButtonKind.Secondary, "browser_create", true);
                LobbyActionStyle(host.Create, ButtonKind.Secondary);
                menuFacts.Text = host.SteamAvailable
                    ? host.Text("Quick host: Steam friends and LAN.\nCustom room: set a name and Steam visibility.",
                        "快速建房允许 Steam 好友和局域网玩家加入。\n自定义建房可设置房间名称和 Steam 可见性。")
                    : host.Text("Quick host opens a LAN room.\nCustom rooms require Steam.",
                        "快速建房将创建局域网房间。\n自定义建房需要 Steam 在线。");
                LobbyPlace(menuFacts, x, 462, width, 64, s);
                LobbyPlace(host.Status, x, 532, width, page.Bottom - 548, s);
                LobbyLabelStyle(host.Status, 16);
                host.Status.WordWrap = true;

                float right = page.RightX + LobbyMetrics.LobbyGap;
                float cardWidth = page.RightWidth - 2 * LobbyMetrics.LobbyGap;
                LobbyPlace(menuGate, right + (cardWidth - 112) / 2, 178, 112, 112, s);
                LobbyPlace(menuGateCaption, right, 298, cardWidth, 32, s);
                menuGateCaption.Text = host.Text("CONTINUE LAST RUN", "继续上一局");
                LobbyHeading(menuGateCaption, 22);
                LobbyPlace(host.SteamStatus, right, 344, cardWidth, page.Bottom - 498, s);
                LobbyLabelStyle(host.SteamStatus, 16);
                host.SteamStatus.WordWrap = true;
                host.ContinueHost.Text = host.Text("RESUME AS HOST", "以房主身份继续");
                host.Reconnect.Text = host.Text("REJOIN AS PLAYER", "以队员身份重新加入");
                host.ContinueHost.IsEnabled = !busy && host.CanContinueHost;
                host.Reconnect.IsEnabled = !busy && host.CanReconnect;
                LobbyPlace(host.ContinueHost, right, page.Bottom - 138, cardWidth, LobbyMetrics.LobbyAction, s);
                LobbyPlace(host.Reconnect, right, page.Bottom - 74, cardWidth, LobbyMetrics.LobbyAction, s);
                LobbyActionStyle(host.ContinueHost, ButtonKind.Secondary);
                LobbyActionStyle(host.Reconnect, ButtonKind.Secondary);
            }
            else if (create)
            {
                menuFieldTitle.Text = host.Text("ROOM NAME", "房间名称");
                LobbyPlace(host.RoomName, x, 172, width, LobbyMetrics.LobbyAction, s);
                host.RoomName.TextScale = LobbyMetrics.LobbyTextScale(20f, host.RoomName.Font.FontSize,
                    LobbyPixelsPerUnit(host.RoomName));
                host.RoomName.ReadOnly = busy;
                host.Create.IsEnabled = !busy && host.Visibility != SteamRoomVisibility.Unselected
                    && SteamRoomText.Clean(host.RoomName.Text, 64).Length > 0;
                host.Create.Text = busy ? host.Text("CREATING", "创建中...")
                    : host.Text("CREATE ROOM", "创建房间");
                menuVisibilityTitle.Text = host.Text("STEAM VISIBILITY", "Steam 可见性");
                LobbyPlace(menuVisibilityTitle, x, 238, width, 28, s);
                LobbyHeading(menuVisibilityTitle, 20);
                LobbyPlace(host.Public, x, 276, half, LobbyMetrics.LobbyRow, s);
                LobbyPlace(host.Friends, x + half + LobbyMetrics.LobbyGap, 276, half, LobbyMetrics.LobbyRow, s);
                SetVisibilitySegments(!busy);
                bool repair = host.NeedsRepair;
                LobbyPlace(host.SteamStatus, x, 404, width, repair ? 176 : 70, s);
                LobbyLabelStyle(host.SteamStatus, 16);
                host.SteamStatus.WordWrap = true;
                menuFacts.IsVisible = !repair;
                menuFacts.Text = host.Text("Steam + LAN   /   Up to 4 players\nVersion and content are checked on creation.",
                    "Steam + 局域网双通   /   最多 4 人\n创建时自动校验版本与内容。");
                LobbyPlace(menuFacts, x, 490, width, 96, s);
            }
            else if (join)
            {
                LobbyPlace(host.AddressLabel, x, 156, width, 32, s);
                LobbyHeading(host.AddressLabel, 20);
                LobbyPlace(host.Address, x, 204, width, LobbyMetrics.LobbyAction, s);
                host.Address.TextScale = LobbyMetrics.LobbyTextScale(20f, host.Address.Font.FontSize,
                    LobbyPixelsPerUnit(host.Address));
                LobbyPlace(menuFacts, x, 270, width, 62, s);
                LobbyLabelStyle(menuFacts, 16);
                menuFacts.WordWrap = true;
                menuFacts.Text = host.Text("Paste the host's LAN address or Steam room ID with Ctrl+V. Press Enter to join.",
                    "请房主复制局域网地址或 Steam 房间号。按 Ctrl+V 粘贴，回车加入。");
                LobbyPlace(host.SteamStatus, x, 342, width, 154, s);
                LobbyPlace(host.Status, x, host.IsConnecting ? 276 : 506, width, host.IsConnecting ? 240 : 96, s);
                LobbyLabelStyle(host.SteamStatus, 18);
                LobbyLabelStyle(host.Status, 18);
                host.Status.WordWrap = host.SteamStatus.WordWrap = true;
            }
            else
            {
                LobbyPlace(host.SteamStatus, x, 142, width, 120, s);
                LobbyLabelStyle(host.SteamStatus, 16);
                host.SteamStatus.WordWrap = true;
                LobbyPlace(host.SteamHost, x, 278, width, LobbyMetrics.LobbyAction, s);
                LobbyPlace(host.SteamJoin, x, 342, width, LobbyMetrics.LobbyAction, s);
                LobbyPlace(host.Browse, x, 406, width, LobbyMetrics.LobbyAction, s);
                LobbyActionStyle(host.SteamHost, ButtonKind.Primary);
                LobbyActionStyle(host.SteamJoin, ButtonKind.Secondary);
                LobbyActionStyle(host.Browse, ButtonKind.Secondary);
            }
        }
    }
}
