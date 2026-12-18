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

    public partial class EtgMultiplayerPlugin
    {
        // 联机大厅与结算页、ESC 设置同一套主题「黄铜与暗紫」（src/EtgMultiplayerUiTheme.cs）。
        // 下面四个名字别处在用，保持原名、改成主题令牌的别名：LobbyGreen 原来表示「自己 / 选中」，
        // 现在就是亮黄铜；只有「已准备 / 成功」才用薄荷绿（LobbyMint），重连保留用天蓝（LobbySky），
        // 未准备等低强调状态用 Faint。
        private static readonly Color32 LobbyInk = UiTheme.Ink;
        private static readonly Color32 LobbyMuted = UiTheme.Muted;
        private static readonly Color32 LobbyGreen = UiTheme.BrassBright;
        private static readonly Color32 LobbyCoral = UiTheme.Crimson;
        private static readonly Color32 LobbyMint = UiTheme.Mint;
        private static readonly Color32 LobbySky = UiTheme.Sky;
        private static readonly Color32 LobbyFaint = UiTheme.Faint;
        // 主题里没有的两档危险按钮状态色（与 UiTheme.Button 的悬停色同值），按规定在本文件自己定义。
        private static readonly Color32 LobbyDangerHover = new Color32(122, 46, 52, 255);
        private static readonly Color32 LobbyDangerPressed = new Color32(70, 26, 31, 255);
        // 顶栏下沿 / 底栏上沿的黄铜细线：与结算页同一做法（黄铜 55% 压在深紫栏上），这里预混成不透明色
        // （Band 19,15,26 与 Brass 222,176,92 按 0.55 混合 = 130,103,62）。
        private static readonly Color32 LobbyRule = new Color32(130, 103, 62, 255);

        private dfTextureSprite menuHeaderRule, menuSearchRing;
        private LobbyFrame menuListFrame, menuDetailFrame;

        private readonly LobbyChromeManager lobbyChrome = new LobbyChromeManager();
        private dfTextureSprite menuDivider { get { return lobbyChrome.Divider; } }
        private dfTextureSprite menuGate { get { return lobbyChrome.Gate; } }
        private dfLabel menuFieldTitle { get { return lobbyChrome.FieldTitle; } }
        private dfLabel menuVisibilityTitle { get { return lobbyChrome.VisibilityTitle; } }
        private dfLabel menuGateCaption { get { return lobbyChrome.GateCaption; } }

        private sealed class LobbyPresentationState
        {
            public dfTextureSprite menuTopRule, menuBottomRule, menuTitleBar, menuTabRule;
            public dfTextureSprite menuAddressRing, menuRoomNameRing;
            public LobbyFrame menuGateFrame;
        }

        private readonly LobbyPresentationState lobbyPresentationState = new LobbyPresentationState();

        // 按钮的五种身份（与结算页同语义）：主操作 = 黄铜、次要 = 抬起的暗紫面、危险 = 绯红；
        // 安静（透明底、悬停才有底色）与页签（当前页签亮黄铜字 + 下划线）；选项被选中 = 黄铜底；行 = 房间列表行。
        private enum LobbyButtonKind { Primary, Secondary, Danger, Quiet, Tab, TabActive, Selected, Row }

        // 一块带框面板：外层描边色矩形 + 内缩一圈的底色矩形（可再加四颗角铆钉）。
        // 比四条边线少一半控件，且都不可交互。
        private sealed class LobbyFrame
        {
            public dfTextureSprite Edge, Fill;
            public dfTextureSprite[] Rivets;
        }

        private static void LobbyPlace(dfControl control, float x, float y, float w, float h, float s)
        {
            if (control == null) return;
            control.RelativePosition = new Vector3(x * s, y * s, 0f);
            control.Size = new Vector2(w * s, h * s);
        }

        // 1 个设计像素的线宽取整到整数 GUI 单位：1.5 倍分辨率下边线不会一粗一细。
        private static float LobbyLine(float s)
        {
            return Mathf.Max(1f, Mathf.Round(s));
        }

        // 直接按 GUI 单位摆放（不再乘缩放），给 1~3 像素的细线与描边用。
        private static void LobbyPlaceRaw(dfControl control, float x, float y, float w, float h)
        {
            if (control == null) return;
            control.RelativePosition = new Vector3(x, y, 0f);
            control.Size = new Vector2(Mathf.Max(0f, w), Mathf.Max(0f, h));
        }

        private static LobbyFrame LobbyMakeFrame(dfPanel parent, string name, Color32 edge, Color32 fill, bool rivets)
        {
            LobbyFrame frame = new LobbyFrame();
            frame.Edge = LobbyImage(parent, name + "Edge", Texture2D.whiteTexture, edge);
            frame.Fill = LobbyImage(parent, name + "Fill", Texture2D.whiteTexture, fill);
            if (rivets)
            {
                frame.Rivets = new dfTextureSprite[4];
                for (int i = 0; i < frame.Rivets.Length; i++)
                    frame.Rivets[i] = LobbyImage(parent, name + "Rivet" + i, Texture2D.whiteTexture, edge);
            }
            return frame;
        }

        // 外框 (x,y,w,h) 为设计坐标：描边 = 1 个设计像素（取整），底色在其内侧。
        private static void LobbyPlaceFrame(LobbyFrame frame, float x, float y, float w, float h, float s)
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

        private static void LobbyShowFrame(LobbyFrame frame, bool visible)
        {
            if (frame == null) return;
            frame.Edge.IsVisible = visible;
            frame.Fill.IsVisible = visible;
            if (frame.Rivets == null) return;
            foreach (dfTextureSprite rivet in frame.Rivets) rivet.IsVisible = visible;
        }

        private static void LobbyFrameColors(LobbyFrame frame, Color32 edge, Color32 fill)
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

        private static void LobbyStackFrame(List<dfControl> stack, LobbyFrame frame)
        {
            if (frame == null) return;
            stack.Add(frame.Edge);
            stack.Add(frame.Fill);
            if (frame.Rivets != null)
                foreach (dfTextureSprite rivet in frame.Rivets) stack.Add(rivet);
        }

        // 输入框的 1 像素描边：藏在输入框下面、比它大一圈；聚焦时变黄铜，平时是 Border。
        private static void LobbySyncRing(dfTextureSprite ring, dfControl box, float s)
        {
            if (ring == null || box == null) return;
            float unit = LobbyLine(s);
            ring.RelativePosition = new Vector3(box.RelativePosition.x - unit, box.RelativePosition.y - unit, 0f);
            ring.Size = new Vector2(box.Size.x + 2f * unit, box.Size.y + 2f * unit);
            ring.IsVisible = box.IsVisible;
            ring.Color = box.HasFocus ? UiTheme.Brass : UiTheme.Border;
        }

        // 只管字号与排版，不动颜色（颜色由数据驱动的调用处自己定，避免被后一次排版冲掉）。
        private static void LobbyLabelMetrics(dfLabel label, float pixels)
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
        private static float LobbyPixelsPerUnit(dfControl control)
        {
            dfGUIManager manager = control == null ? null : control.GUIManager;
            if (manager == null) return 0f;
            return LobbyMetrics.LobbyScreenScale(1f, manager.GetScreenSize().y, Screen.height);
        }

        private static void LobbyLabelStyle(dfLabel label, float pixels)
        {
            LobbyLabelMetrics(label, pixels);
            label.Color = LobbyInk;
        }

        // 分节标题（房间详情 / 房间名称 / IP 直连 / 队伍）：亮黄铜。
        private static void LobbyHeading(dfLabel label, float pixels)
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

        private static string FitLobbyLabel(dfLabel label, string value)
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

        private enum LobbyCheckState { Unchecked, Checked, Pending }

        // 选项只在这里写状态。图标缺失、字库无特殊符号或控件只读时仍能读出原值。
        private void SetLobbyCheck(dfButton button, LobbyCheckState state, string caption, bool enabled)
        {
            bool on = state == LobbyCheckState.Checked;
            bool waiting = state == LobbyCheckState.Pending;
            button.IsEnabled = enabled && !waiting;
            button.Text = (waiting ? "[?] " : on ? "[x] " : "[ ] ") + caption;
            LobbyActionStyle(button, on ? LobbyButtonKind.Selected : LobbyButtonKind.Secondary,
                waiting ? null : on ? "browser_check_on" : "browser_check_off", true);
            button.TextAlignment = TextAlignment.Left;
            button.DisabledTextColor = waiting ? LobbySky : on ? UiTheme.Brass : LobbyMuted;
        }

        private void SetLobbySegment(dfButton button, bool active, string caption, bool enabled, bool tab)
        {
            button.IsEnabled = enabled;
            button.Text = caption;
            LobbyActionStyle(button, tab ? (active ? LobbyButtonKind.TabActive : LobbyButtonKind.Tab)
                : (active ? LobbyButtonKind.Selected : LobbyButtonKind.Secondary));
            dfTextureSprite line = button.Find<dfTextureSprite>("EtgmTabLine");
            if (line == null)
            {
                line = button.AddControl<dfTextureSprite>();
                line.name = "EtgmTabLine";
                line.Pivot = dfPivotPoint.TopLeft;
                line.Texture = Texture2D.whiteTexture;
                line.IsInteractive = line.CanFocus = false;
            }
            float thickness = Mathf.Max(2f, Mathf.Round(3f * PanelLayoutScale(networkMenu.Size)));
            line.Color = line.DisabledColor = enabled ? UiTheme.Brass : UiTheme.Copper;
            LobbyPlaceRaw(line, 0, button.Height - thickness, button.Width, thickness);
            line.IsVisible = active;
        }

        private void SetVisibilitySegments(bool enabled)
        {
            // Sockets 创建前可改选公开，但已创建的好友房不能转为公开。
            bool canSelectPublic = enabled && SelectedSteamBackendKind() == SteamBackendKind.Sockets
                && (networkMenuView == NetworkMenuView.SteamCreate || steamRoomVisibility == SteamRoomVisibility.Public);
            SetLobbySegment(networkSteamPublicButton, steamRoomVisibility == SteamRoomVisibility.Public,
                MenuText("PUBLIC", "公开"), canSelectPublic, false);
            SetLobbySegment(networkSteamFriendsButton, steamRoomVisibility == SteamRoomVisibility.Friends,
                MenuText("FRIENDS ONLY", "仅好友可见"), enabled, false);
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
            icon.Texture = LobbySprite(sprite, browser);
            icon.IsVisible = icon.Texture != null;
            if (icon.Texture == null) return;
            icon.Color = Color.white;
            icon.DisabledColor = new Color32(196, 186, 196, 255);
            float s = PanelLayoutScale(networkMenu.Size);
            float size = Mathf.Min(24f * s, button.Height - 10f * s);
            float inset = 12f * s;
            LobbyPlaceRaw(icon, iconOnly ? (button.Width - size) / 2f : inset,
                (button.Height - size) / 2f, size, size);
            if (iconOnly) button.Text = "";
            else button.Padding = new RectOffset(Mathf.RoundToInt(inset + size + 8f * s),
                Mathf.RoundToInt(inset), 0, 0);
        }

        private void LobbyActionStyle(dfButton button, LobbyButtonKind kind,
            string sprite = null, bool browser = false, bool iconOnly = false)
        {
            LobbyButtonStyle(button, networkAddressInput.Atlas, "input-fill", kind);
            if (sprite != null) LobbyButtonIcon(button, sprite, browser, iconOnly);
            else
            {
                dfTextureSprite icon = button.Find<dfTextureSprite>("EtgmActionIcon");
                if (icon != null) icon.IsVisible = false;
            }
        }

        private static void LobbyButtonStyle(dfButton button, dfAtlas atlas, string fill, LobbyButtonKind kind)
        {
            button.Atlas = atlas;
            button.BackgroundSprite = button.HoverSprite = button.PressedSprite
                = button.FocusSprite = button.DisabledSprite = fill;
            Color32 normal, hover, pressed;
            Color32 ink = LobbyInk, hoverInk = LobbyInk;
            switch (kind)
            {
                case LobbyButtonKind.Secondary:
                    normal = UiTheme.SurfaceRaised; hover = UiTheme.SurfaceHover; pressed = UiTheme.Surface;
                    hoverInk = UiTheme.BrassBright;
                    break;
                case LobbyButtonKind.Danger:
                    normal = UiTheme.CrimsonDeep; hover = LobbyDangerHover; pressed = LobbyDangerPressed;
                    break;
                case LobbyButtonKind.Quiet:
                    normal = Color.clear; hover = UiTheme.SurfaceHover; pressed = UiTheme.SurfaceRaised;
                    hoverInk = UiTheme.BrassBright;
                    break;
                case LobbyButtonKind.Tab:
                    normal = Color.clear; hover = UiTheme.SurfaceHover; pressed = UiTheme.SurfaceRaised;
                    ink = LobbyMuted;
                    break;
                case LobbyButtonKind.TabActive:
                    normal = Color.clear; hover = UiTheme.SurfaceHover; pressed = UiTheme.SurfaceRaised;
                    ink = hoverInk = UiTheme.BrassBright;
                    break;
                case LobbyButtonKind.Selected:
                    normal = UiTheme.BrassDeep; hover = UiTheme.BrassHover; pressed = UiTheme.BrassPressed;
                    ink = hoverInk = UiTheme.BrassBright;
                    break;
                case LobbyButtonKind.Row:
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
            button.DisabledColor = kind == LobbyButtonKind.Selected ? UiTheme.BrassPressed : UiTheme.Disabled;
            button.TextColor = ink;
            button.HoverTextColor = button.FocusTextColor = button.PressedTextColor = hoverInk;
            button.DisabledTextColor = kind == LobbyButtonKind.Selected ? UiTheme.Brass : LobbyFaint;
            button.TextScaleMode = dfTextScaleMode.None;
            button.TextScale = LobbyMetrics.LobbyTextScale(18f, button.Font == null ? 16 : button.Font.FontSize, LobbyPixelsPerUnit(button));
            button.Padding = new RectOffset(12, 12, 0, 0);
            button.TextAlignment = TextAlignment.Center;
            button.VerticalAlignment = dfVerticalAlignment.Middle;
            button.Shadow = false;
        }

        // 输入框：深底（Backdrop）、奶白字、亮黄铜光标、黄铜色选区；1 像素描边由 LobbySyncRing 另画。
        private static void LobbyInputStyle(dfTextbox box)
        {
            if (box == null) return;
            box.Color = UiTheme.Backdrop;
            box.TextColor = LobbyInk;
            box.CursorColor = UiTheme.BrassBright;
            box.SelectionBackgroundColor = new Color32(UiTheme.BrassHover.r, UiTheme.BrassHover.g,
                UiTheme.BrassHover.b, 200);
        }

        private static dfTextureSprite LobbyImage(dfPanel parent, string name, Texture texture, Color color)
        {
            dfTextureSprite image = parent.AddControl<dfTextureSprite>();
            image.name = name;
            image.Texture = texture;
            image.Color = color;
            image.Pivot = dfPivotPoint.TopLeft;
            image.IsInteractive = image.CanFocus = false;
            return image;
        }

        // DrawVersionBadge 传入整数 Screen.width/height。实屏入口优先用原有时钟下方的右上定位；
        // 原生货币占角时，退回 float 版的底栏专属空位，非大厅页面的定位不变。
        private Rect VersionBadgeBounds(int screenWidth, int screenHeight, float width, int placement, Rect slot)
        {
            if (placement == VersionBadgeLobbySlot)
            {
                if (versionBadgeTailState.hudCornerShift == 0f && width + 12f <= screenWidth * LobbyMetrics.LobbyMaxRailShare)
                    return VersionBadgeBoundsBelow(screenWidth, width, 0f);
                width = Mathf.Min(width, slot.width);
            }
            return VersionBadgeBounds((float)screenWidth, screenHeight, width, placement, slot);
        }

        private sealed class LobbyChromeManager
        {
            private dfTextureSprite menuBackdrop, menuTopBand, menuBottomBand, menuDivider, menuGate;
            private dfLabel menuSubtitle, menuFieldTitle, menuVisibilityTitle, menuFacts, menuGateCaption;
            private dfButton menuIpTab, menuRoomIdButton;

            internal dfTextureSprite Backdrop { get { return menuBackdrop; } }
            internal dfTextureSprite TopBand { get { return menuTopBand; } }
            internal dfTextureSprite BottomBand { get { return menuBottomBand; } }
            internal dfTextureSprite Divider { get { return menuDivider; } }
            internal dfTextureSprite Gate { get { return menuGate; } }
            internal dfLabel Subtitle { get { return menuSubtitle; } }
            internal dfLabel FieldTitle { get { return menuFieldTitle; } }
            internal dfLabel VisibilityTitle { get { return menuVisibilityTitle; } }
            internal dfLabel Facts { get { return menuFacts; } }
            internal dfLabel GateCaption { get { return menuGateCaption; } }
            internal dfButton IpTab { get { return menuIpTab; } }
            internal dfButton RoomIdButton { get { return menuRoomIdButton; } }

            internal void EnsureBuilt(EtgMultiplayerPlugin owner)
            {
                if (menuBackdrop != null) return;
                menuBackdrop = LobbyImage(owner.networkMenu, "EtgmDecorBackground", Texture2D.whiteTexture, UiTheme.Surface);
                menuTopBand = LobbyImage(owner.networkMenu, "EtgmDecorTop", Texture2D.whiteTexture, UiTheme.Band);
                menuBottomBand = LobbyImage(owner.networkMenu, "EtgmDecorBottom", Texture2D.whiteTexture, UiTheme.Band);
                owner.lobbyPresentationState.menuTopRule = LobbyImage(owner.networkMenu, "EtgmDecorTopRule", Texture2D.whiteTexture, LobbyRule);
                owner.lobbyPresentationState.menuBottomRule = LobbyImage(owner.networkMenu, "EtgmDecorBottomRule", Texture2D.whiteTexture, LobbyRule);
                owner.lobbyPresentationState.menuTitleBar = LobbyImage(owner.networkMenu, "EtgmDecorTitleBar", Texture2D.whiteTexture, UiTheme.Brass);
                menuDivider = LobbyImage(owner.networkMenu, "EtgmDecorDivider", Texture2D.whiteTexture, UiTheme.Border);
                owner.lobbyPresentationState.menuTabRule = LobbyImage(owner.networkMenu, "EtgmDecorTabRule", Texture2D.whiteTexture, UiTheme.Line);
                owner.lobbyPresentationState.menuGateFrame = LobbyMakeFrame(owner.networkMenu, "EtgmDecorGateFrame", UiTheme.Border, UiTheme.Band, true);
                owner.menuListFrame = LobbyMakeFrame(owner.networkMenu, "EtgmDecorListFrame", UiTheme.Border, UiTheme.Band, true);
                owner.menuDetailFrame = LobbyMakeFrame(owner.networkMenu, "EtgmDecorDetailFrame", UiTheme.Border, UiTheme.Band, true);
                owner.menuHeaderRule = LobbyImage(owner.networkMenu, "EtgmDecorHeaderRule", Texture2D.whiteTexture, UiTheme.Line);
                owner.menuSearchRing = LobbyImage(owner.networkMenu, "EtgmDecorSearchRing", Texture2D.whiteTexture, UiTheme.Border);
                owner.lobbyPresentationState.menuAddressRing = LobbyImage(owner.networkMenu, "EtgmDecorAddressRing", Texture2D.whiteTexture, UiTheme.Border);
                owner.lobbyPresentationState.menuRoomNameRing = LobbyImage(owner.networkMenu, "EtgmDecorRoomNameRing", Texture2D.whiteTexture, UiTheme.Border);
                menuGate = LobbyImage(owner.networkMenu, "EtgmDecorGate", owner.LobbySprite("gate_0", false), Color.white);
                // 全部装饰都压在所有控件之下；先后顺序 = 页底 → 栏 → 黄铜线 → 面板 → 描边。
                List<dfControl> back = new List<dfControl> { menuBackdrop, menuTopBand, menuBottomBand,
                    owner.lobbyPresentationState.menuTopRule, owner.lobbyPresentationState.menuBottomRule, owner.lobbyPresentationState.menuTitleBar, owner.lobbyPresentationState.menuTabRule };
                LobbyStackFrame(back, owner.ruleCard);
                back.Add(menuDivider);
                LobbyStackFrame(back, owner.lobbyPresentationState.menuGateFrame);
                LobbyStackFrame(back, owner.menuListFrame);
                LobbyStackFrame(back, owner.menuDetailFrame);
                back.Add(owner.menuHeaderRule);
                back.Add(owner.menuSearchRing);
                back.Add(owner.lobbyPresentationState.menuAddressRing);
                back.Add(owner.lobbyPresentationState.menuRoomNameRing);
                LobbySendBack(back);
                menuSubtitle = owner.CreateNetworkMenuLabel("EtgmPageSubtitle");
                menuFieldTitle = owner.CreateNetworkMenuLabel("EtgmPageFieldTitle");
                menuVisibilityTitle = owner.CreateNetworkMenuLabel("EtgmPageVisibility");
                menuFacts = owner.CreateNetworkMenuLabel("EtgmPageFacts");
                menuFacts.WordWrap = true;
                menuGateCaption = owner.CreateNetworkMenuLabel("EtgmPageGateCaption");
                menuGateCaption.TextAlignment = TextAlignment.Center;
                menuIpTab = owner.CreateNetworkMenuButton("EtgmIpTab", delegate { owner.SetNetworkMenuView(NetworkMenuView.Choose); });
                menuRoomIdButton = owner.CreateNetworkMenuButton("EtgmRoomIdJoin",
                    delegate { owner.SetNetworkMenuView(NetworkMenuView.Join); });
            }

            internal void ClearForRebuild()
            {
                menuBackdrop = menuTopBand = menuBottomBand = menuDivider = menuGate = null;
                menuSubtitle = menuFieldTitle = menuVisibilityTitle = menuFacts = menuGateCaption = null;
                menuIpTab = menuRoomIdButton = null;
            }
        }

        private void LayoutLobbyHeader(float w, float screenScale, float s, bool browser, bool choose, bool board)
        {
            bool connecting = networkMenuView == NetworkMenuView.Connecting;
            bool join = connecting || networkMenuView == NetworkMenuView.Join;
            bool create = networkMenuView == NetworkMenuView.SteamCreate;
            float textWidth = w - (board || browser ? 430f : 176f);
            LobbyPlace(lobbyPresentationState.menuTitleBar, LobbyMetrics.LobbyMargin, 16, 4, 58, s);
            LobbyPlace(networkMenuTitle, LobbyMetrics.LobbyMargin + LobbyMetrics.LobbyGap, 12, textWidth, 36, s);
            LobbyLabelStyle(networkMenuTitle, 28);
            networkMenuTitle.Text = board ? MenuText("TEAM ROOM", "组队大厅")
                : create ? MenuText("CREATE ROOM", "创建房间")
                : join ? MenuText("JOIN BY ID / IP", "房间号 / IP 加入")
                : MenuText("MULTIPLAYER", "联机大厅");
            bool error = !HasManualPeer && !hosting && !steamJoining && !string.IsNullOrEmpty(linkError);
            bool steam = steamLobby != null && steamLobby.SteamEntryAvailable;
            LobbyPlace(lobbyChrome.Subtitle, LobbyMetrics.LobbyMargin + LobbyMetrics.LobbyGap, 52, textWidth, 26, s);
            LobbyLabelStyle(lobbyChrome.Subtitle, 16);
            lobbyChrome.Subtitle.Color = error ? LobbyCoral : board ? LobbyMint : LobbyMuted;
            lobbyChrome.Subtitle.Text = error ? FitLobbyLabel(lobbyChrome.Subtitle, linkError)
                : connecting ? MenuText("CONNECTING...", "正在连接...")
                : board ? (IsClient ? MenuText("CLIENT", "队员") : MenuText("HOST", "房主"))
                    + (SteamHasLobby ? UsesUdpTransport ? "  /  Steam + LAN" : "  /  Steam" : "  /  LAN")
                : steam ? MenuText("Steam online  /  LAN", "Steam 在线  /  局域网")
                : MenuText("Steam offline  /  LAN available", "Steam 离线  /  可用局域网");
            if (!error) lobbyChrome.Subtitle.Tooltip = "";
            LobbyPlace(networkBackButton, w - 112, LobbyMetrics.LobbyTopActionY(screenScale), 76, 44, s);
            networkBackButton.Tooltip = connecting ? MenuText("Cancel", "取消连接") : MenuText("Back", "返回");
            networkBackButton.Text = networkBackButton.Tooltip;
            LobbyActionStyle(networkBackButton, LobbyButtonKind.Quiet, "browser_back", true, true);

            lobbyChrome.IpTab.IsVisible = lobbyPresentationState.menuTabRule.IsVisible = browser || choose;
            if (!lobbyChrome.IpTab.IsVisible) return;
            LobbyPlaceRaw(lobbyPresentationState.menuTabRule, LobbyMetrics.LobbyMargin * s, 142f * s, networkMenu.Width - 2 * LobbyMetrics.LobbyMargin * s, LobbyLine(s));
            LobbyPlace(networkSteamPublicButton, LobbyMetrics.LobbyMargin, 98, 192, LobbyMetrics.LobbyRow, s);
            LobbyPlace(networkSteamFriendsButton, LobbyMetrics.LobbyMargin + 200, 98, 192, LobbyMetrics.LobbyRow, s);
            LobbyPlace(lobbyChrome.IpTab, LobbyMetrics.LobbyMargin + 400, 98, 216, LobbyMetrics.LobbyRow, s);
            SetLobbySegment(networkSteamPublicButton, browser && !directoryFriends, MenuText("PUBLIC ROOMS", "公开房间"), true, true);
            SetLobbySegment(networkSteamFriendsButton, browser && directoryFriends, MenuText("FRIEND ROOMS", "好友房间"), true, true);
            SetLobbySegment(lobbyChrome.IpTab, choose, MenuText("DIRECT / RESUME", "直连 / 续档"), true, true);
        }

        private void LayoutMenuPresentation()
        {
            if (networkMenu == null) return;
            lobbyChrome.EnsureBuilt(this);
            Vector2 screen = networkMenu.GUIManager.GetScreenSize();
            float s = PanelLayoutScale(screen);
            float w = screen.x / s, h = screen.y / s;
            float screenScale = LobbyMetrics.LobbyScreenScale(s, screen.y, Screen.height);
            LobbyLayout page = new LobbyLayout(w, h);
            float headerRight = LobbyMetrics.LobbyHeaderRight(w, screenScale, versionBadgeWidth);
            lobbyBadgeSlot = LobbyMetrics.LobbyBadgeSlot(w, h, screenScale);
            bool browser = networkMenuView == NetworkMenuView.SteamBrowser;
            bool choose = networkMenuView == NetworkMenuView.Choose;
            bool create = networkMenuView == NetworkMenuView.SteamCreate;
            bool board = networkMenuView == NetworkMenuView.Steam && TeamRoomOpen();
            bool join = networkMenuView == NetworkMenuView.Join || networkMenuView == NetworkMenuView.Connecting;
            networkMenu.RelativePosition = Vector3.zero;
            networkMenu.Size = screen;
            networkMenu.BringToFront();
            float rule = Mathf.Max(1f, Mathf.Round(2f * s));
            LobbyPlace(lobbyChrome.Backdrop, 0, 0, w, h, s);
            LobbyPlace(lobbyChrome.TopBand, 0, 0, w, LobbyMetrics.LobbyHeader, s);
            LobbyPlace(lobbyChrome.BottomBand, 0, h - LobbyMetrics.LobbyFooter, w, LobbyMetrics.LobbyFooter, s);
            LobbyPlaceRaw(lobbyPresentationState.menuTopRule, 0, LobbyMetrics.LobbyHeader * s, screen.x, rule);
            LobbyPlaceRaw(lobbyPresentationState.menuBottomRule, 0, (h - LobbyMetrics.LobbyFooter) * s, screen.x, rule);
            LayoutLobbyHeader(headerRight, screenScale, s, browser, choose, board);

            bool form = !browser && !board;
            LobbyShowFrame(lobbyPresentationState.menuGateFrame, form);
            LobbyShowFrame(menuListFrame, !board);
            LobbyShowFrame(menuDetailFrame, !form);
            menuHeaderRule.IsVisible = lobbyChrome.RoomIdButton.IsVisible = browser;
            menuDivider.IsVisible = board;
            menuFieldTitle.IsVisible = create || choose || board;
            menuVisibilityTitle.IsVisible = create || board;
            lobbyChrome.Facts.IsVisible = create || choose;
            menuGateCaption.IsVisible = !browser;
            menuGate.IsVisible = !board && menuGate.Texture != null;
            if (!browser) menuSearchRing.IsVisible = false;

            // 主动作始终停在底栏右端，辅助操作在左端；中间留给原生占角时的角标。
            dfButton primary = browser ? browserJoin : board ? networkSteamStartButton
                : create ? networkSteamCreateButton : choose ? networkHostButton : join ? networkConnectButton : null;
            if (primary != null)
            {
                LobbyPlace(primary, w - LobbyMetrics.LobbyMargin - 288, page.FooterY, 288, LobbyMetrics.LobbyAction, s);
                LobbyActionStyle(primary, LobbyButtonKind.Primary, create || choose ? "browser_create"
                    : browser ? "browser_join" : null, true);
            }
            if (browser)
            {
                lobbyChrome.RoomIdButton.Text = MenuText("JOIN BY ID / IP", "房间号 / IP 加入");
                LobbyPlace(lobbyChrome.RoomIdButton, LobbyMetrics.LobbyMargin, page.FooterY, 260, LobbyMetrics.LobbyAction, s);
                LobbyActionStyle(lobbyChrome.RoomIdButton, LobbyButtonKind.Secondary, "browser_join", true);
                LayoutBrowser(page, headerRight, screen, s);
                UpdateBrowser();
            }
            else if (board) LayoutSteamBoard(page, headerRight, screen, s);
            else
            {
                float top = choose ? 158 : LobbyMetrics.LobbyHeader + LobbyMetrics.LobbyGap;
                LobbyPlaceFrame(menuListFrame, LobbyMetrics.LobbyMargin, top, page.LeftWidth, page.Bottom - top, s);
                LobbyPlaceFrame(lobbyPresentationState.menuGateFrame, page.RightX, top, page.RightWidth, page.Bottom - top, s);
                float centerY = (top + page.Bottom) * 0.5f;
                LobbyPlace(menuGate, page.RightX + (page.RightWidth - 256) / 2, centerY - 152, 256, 256, s);
                LobbyPlace(menuGateCaption, page.RightX, centerY + 124, page.RightWidth, 36, s);
                menuGateCaption.Text = MenuText("ASSEMBLY FOYER", "集结前厅");
                LobbyHeading(menuGateCaption, 23);
                LayoutLobbyForm(page, s, choose, create, join);
            }
            LobbySyncRing(lobbyPresentationState.menuAddressRing, networkAddressInput, s);
            LobbySyncRing(lobbyPresentationState.menuRoomNameRing, networkSteamRoomNameInput, s);
            MatchMenuLayer(networkMenu);
        }

        private void LayoutLobbyForm(LobbyLayout page, float s, bool choose, bool create, bool join)
        {
            float x = LobbyMetrics.LobbyMargin * 2, width = page.LeftWidth - 2 * LobbyMetrics.LobbyMargin;
            float half = (width - LobbyMetrics.LobbyGap) / 2;
            bool busy = create && steamLobby != null && steamLobby.Phase == SteamLobbyPhase.CreatingLobby;
            networkMidRunJoinButton.IsVisible = choose || create;
            if (choose || create)
            {
                LobbyPlace(networkMidRunJoinButton, x, choose ? 238 : 342, half, LobbyMetrics.LobbyRow, s);
                SetLobbyCheck(networkMidRunJoinButton, allowMidRunJoin ? LobbyCheckState.Checked : LobbyCheckState.Unchecked,
                    MenuText("Mid-run join", "允许中途加入"), !busy);
                LobbyPlace(menuFieldTitle, x, choose ? 186 : 132, width, 32, s);
                LobbyHeading(menuFieldTitle, 22);
                LobbyLabelStyle(lobbyChrome.Facts, 17);
                lobbyChrome.Facts.WordWrap = true;
            }
            if (choose)
            {
                menuFieldTitle.Text = MenuText("DIRECT / RESUME", "直连与续档");
                networkHostButton.Text = MenuText("HOST ROOM", "创建房间");
                networkJoinButton.Text = MenuText("JOIN BY ID / IP", "房间号 / IP 加入");
                LobbyPlace(networkJoinButton, LobbyMetrics.LobbyMargin, page.FooterY, 260, LobbyMetrics.LobbyAction, s);
                LobbyActionStyle(networkJoinButton, LobbyButtonKind.Secondary, "browser_join", true);
                lobbyChrome.Facts.Text = MenuText(
                    "Host for Steam friends and LAN players. Without Steam, LAN only.\nChoose Create Room in the browser to set visibility.",
                    "这里创建的 Steam 房间仅好友可见，局域网也可加入。Steam 不可用时仅开局域网。\n如需指定可见性，请从房间列表选择「创建房间」。");
                LobbyPlace(lobbyChrome.Facts, x, 308, width, 100, s);
                LobbyPlace(networkReconnectButton, x, 428, half, LobbyMetrics.LobbyRow, s);
                LobbyPlace(networkContinueHostButton, x + half + LobbyMetrics.LobbyGap, 428, half, LobbyMetrics.LobbyRow, s);
                LobbyActionStyle(networkReconnectButton, LobbyButtonKind.Secondary);
                LobbyActionStyle(networkContinueHostButton, LobbyButtonKind.Secondary);
                LobbyPlace(networkMenuStatus, x, 496, width, 92, s);
                LobbyLabelStyle(networkMenuStatus, 16);
                networkMenuStatus.WordWrap = true;
            }
            else if (create)
            {
                menuFieldTitle.Text = MenuText("ROOM NAME", "房间名称");
                LobbyPlace(networkSteamRoomNameInput, x, 172, width, LobbyMetrics.LobbyAction, s);
                networkSteamRoomNameInput.TextScale = LobbyMetrics.LobbyTextScale(20f, networkSteamRoomNameInput.Font.FontSize,
                    LobbyPixelsPerUnit(networkSteamRoomNameInput));
                networkSteamRoomNameInput.ReadOnly = busy;
                networkSteamCreateButton.IsEnabled = !busy && steamRoomVisibility != SteamRoomVisibility.Unselected
                    && SteamRoomText.Clean(networkSteamRoomNameInput.Text, 64).Length > 0;
                networkSteamCreateButton.Text = busy ? MenuText("CREATING", "创建中...")
                    : MenuText("CREATE ROOM", "创建房间");
                menuVisibilityTitle.Text = MenuText("STEAM VISIBILITY", "Steam 可见性");
                LobbyPlace(menuVisibilityTitle, x, 238, width, 28, s);
                LobbyHeading(menuVisibilityTitle, 20);
                LobbyPlace(networkSteamPublicButton, x, 276, half, LobbyMetrics.LobbyRow, s);
                LobbyPlace(networkSteamFriendsButton, x + half + LobbyMetrics.LobbyGap, 276, half, LobbyMetrics.LobbyRow, s);
                SetVisibilitySegments(!busy);
                bool repair = steamAvailabilityReason == SteamGameBridge.InstallFailure;
                LobbyPlace(networkSteamStatus, x, 404, width, repair ? 176 : 70, s);
                LobbyLabelStyle(networkSteamStatus, 16);
                networkSteamStatus.WordWrap = true;
                lobbyChrome.Facts.IsVisible = !repair;
                lobbyChrome.Facts.Text = MenuText("Steam + LAN   /   Up to 4 players\nVersion and content are checked on creation.",
                    "Steam + 局域网双通   /   最多 4 人\n创建时自动校验版本与内容。");
                LobbyPlace(lobbyChrome.Facts, x, 490, width, 96, s);
            }
            else if (join)
            {
                LobbyPlace(networkAddressLabel, x, 156, width, 32, s);
                LobbyHeading(networkAddressLabel, 20);
                LobbyPlace(networkAddressInput, x, 204, width, LobbyMetrics.LobbyAction, s);
                networkAddressInput.TextScale = LobbyMetrics.LobbyTextScale(20f, networkAddressInput.Font.FontSize,
                    LobbyPixelsPerUnit(networkAddressInput));
                LobbyPlace(networkSteamStatus, x, 276, width, 170, s);
                LobbyPlace(networkMenuStatus, x, 466, width, 124, s);
                LobbyLabelStyle(networkSteamStatus, 18);
                LobbyLabelStyle(networkMenuStatus, 18);
                networkMenuStatus.WordWrap = networkSteamStatus.WordWrap = true;
            }
            else
            {
                LobbyPlace(networkSteamStatus, x, 142, width, 120, s);
                LobbyLabelStyle(networkSteamStatus, 16);
                networkSteamStatus.WordWrap = true;
                LobbyPlace(networkSteamHostButton, x, 278, width, LobbyMetrics.LobbyAction, s);
                LobbyPlace(networkSteamJoinButton, x, 342, width, LobbyMetrics.LobbyAction, s);
                LobbyPlace(networkSteamBrowseButton, x, 406, width, LobbyMetrics.LobbyAction, s);
                LobbyActionStyle(networkSteamHostButton, LobbyButtonKind.Primary);
                LobbyActionStyle(networkSteamJoinButton, LobbyButtonKind.Secondary);
                LobbyActionStyle(networkSteamBrowseButton, LobbyButtonKind.Secondary);
            }
        }
    }
}
