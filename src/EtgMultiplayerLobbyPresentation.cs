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

        private dfTextureSprite menuBackdrop, menuTopBand, menuBottomBand, menuDivider, menuGate;
        private dfTextureSprite menuTopRule, menuBottomRule, menuTitleBar, menuHeaderRule, menuTabRule;
        private dfTextureSprite menuSearchRing, menuAddressRing, menuRoomNameRing;
        private LobbyFrame menuGateFrame, menuListFrame, menuDetailFrame;
        private dfLabel menuSubtitle, menuFieldTitle, menuVisibilityTitle, menuFacts, menuGateCaption;
        private dfButton menuIpTab, menuRoomIdButton;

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
            label.TextScale = LobbyTextScale(pixels, label.Font == null ? 16 : label.Font.FontSize, LobbyPixelsPerUnit(label));
            label.Shadow = false;
            label.WordWrap = false;
            label.AutoSize = false;
            label.IsInteractive = label.CanFocus = false;
            label.ProcessMarkup = false;
        }

        // 本控件所在 GUIManager 的「屏幕像素 / 虚拟单位」（LobbyTextScale 的输入）；拿不到时为 0，不抬字号。
        private static float LobbyPixelsPerUnit(dfControl control)
        {
            dfGUIManager manager = control == null ? null : control.GUIManager;
            if (manager == null) return 0f;
            return LobbyScreenScale(1f, manager.GetScreenSize().y, Screen.height);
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

        private void LobbyButtonIcon(dfButton button, string sprite, bool browser, bool iconOnly)
        {
            dfTextureSprite icon = button.Find<dfTextureSprite>("EtgmActionIcon");
            if (icon == null)
            {
                icon = button.AddControl<dfTextureSprite>();
                icon.name = "EtgmActionIcon";
                icon.IsInteractive = icon.CanFocus = false;
            }
            icon.Texture = LobbySprite(sprite, browser);
            icon.IsVisible = icon.Texture != null;
            icon.Color = button.IsEnabled ? Color.white : (Color)UiTheme.Faint;
            float size = Mathf.Min(24, button.Height - 12);
            icon.Size = new Vector2(size, size);
            icon.RelativePosition = new Vector3(iconOnly ? (button.Width - size) / 2 : 14,
                (button.Height - size) / 2, 0);
            if (iconOnly && icon.Texture != null) button.Text = "";
            else button.Padding = new RectOffset(44, 12, 0, 0);
        }

        private static void LobbyQuietButton(dfButton button)
        {
            button.NormalBackgroundColor = Color.clear;
            button.HoverBackgroundColor = button.FocusBackgroundColor = UiTheme.SurfaceHover;
        }

        private static void LobbyButtonStyle(dfButton button, dfAtlas atlas, string fill)
        {
            LobbyButtonStyle(button, atlas, fill, LobbyButtonKind.Primary);
        }

        private static void LobbyButtonStyle(dfButton button, dfAtlas atlas, string fill, LobbyButtonKind kind)
        {
            dfTextureSprite icon = button.Find<dfTextureSprite>("EtgmActionIcon");
            if (icon != null) icon.IsVisible = false;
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
            button.DisabledColor = UiTheme.Disabled;
            button.TextColor = ink;
            button.HoverTextColor = button.FocusTextColor = button.PressedTextColor = hoverInk;
            button.DisabledTextColor = LobbyFaint;
            button.TextScaleMode = dfTextScaleMode.None;
            button.TextScale = LobbyTextScale(18f, button.Font == null ? 16 : button.Font.FontSize, LobbyPixelsPerUnit(button));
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

        // 每个按钮这一帧该用哪种身份。LayoutMenuPresentation 每帧给所有按钮统一刷样式，
        // 所以身份必须在刷样式时就选对（事后再覆盖会让底色每帧来回翻）。
        private LobbyButtonKind LobbyKindFor(dfButton button, bool browser, bool choose, bool board, dfButton activeTab)
        {
            if (button == networkBackButton) return LobbyButtonKind.Quiet;
            bool tabPage = browser || choose;
            if (button == menuIpTab)
                return button == activeTab ? LobbyButtonKind.TabActive : LobbyButtonKind.Tab;
            if (button == networkSteamPublicButton || button == networkSteamFriendsButton)
            {
                if (tabPage) return button == activeTab ? LobbyButtonKind.TabActive : LobbyButtonKind.Tab;
                // 创建页 / 房间内的「公开 / 仅好友可见」：被选中的是黄铜底，另一个是次要按钮。
                bool selected = button == networkSteamPublicButton
                    ? steamRoomVisibility == SteamRoomVisibility.Public
                    : steamRoomVisibility == SteamRoomVisibility.Friends;
                return selected ? LobbyButtonKind.Selected : LobbyButtonKind.Secondary;
            }
            if (button == browserJoinable || button == browserCompatible || button == browserDistance)
                return LobbyButtonKind.Quiet;
            if (button == networkSteamBrowseButton) return browser ? LobbyButtonKind.Quiet : LobbyButtonKind.Primary;
            if (button == networkMidRunJoinButton)
                return allowMidRunJoin ? LobbyButtonKind.Selected : LobbyButtonKind.Secondary;
            if (button == networkFriendlyGoopButton)
                return FoyerLobbyRules.FriendlyGoopDamageAllowed(lobbyRules)
                    ? LobbyButtonKind.Selected : LobbyButtonKind.Secondary;
            if (button == browserPrevious || button == browserNext || button == networkSteamCopyButton
                || button == networkLanCopyButton
                || button == networkLanSwitchButton
                || button == menuRoomIdButton || button == networkReconnectButton
                || button == networkContinueHostButton)
                return LobbyButtonKind.Secondary;
            if (button == networkSteamHostButton) return board ? LobbyButtonKind.Secondary : LobbyButtonKind.Primary;
            if (button == networkSteamJoinButton) return board ? LobbyButtonKind.Danger : LobbyButtonKind.Primary;
            if (networkSteamRoomRows != null)
                foreach (dfButton row in networkSteamRoomRows)
                    if (button == row) return LobbyButtonKind.Row;
            return LobbyButtonKind.Primary;
        }

        private void EnsureMenuPresentation()
        {
            if (menuBackdrop != null) return;
            menuBackdrop = LobbyImage(networkMenu, "EtgmDecorBackground", Texture2D.whiteTexture, UiTheme.Surface);
            menuTopBand = LobbyImage(networkMenu, "EtgmDecorTop", Texture2D.whiteTexture, UiTheme.Band);
            menuBottomBand = LobbyImage(networkMenu, "EtgmDecorBottom", Texture2D.whiteTexture, UiTheme.Band);
            menuTopRule = LobbyImage(networkMenu, "EtgmDecorTopRule", Texture2D.whiteTexture, LobbyRule);
            menuBottomRule = LobbyImage(networkMenu, "EtgmDecorBottomRule", Texture2D.whiteTexture, LobbyRule);
            menuTitleBar = LobbyImage(networkMenu, "EtgmDecorTitleBar", Texture2D.whiteTexture, UiTheme.Brass);
            menuDivider = LobbyImage(networkMenu, "EtgmDecorDivider", Texture2D.whiteTexture, UiTheme.Border);
            menuTabRule = LobbyImage(networkMenu, "EtgmDecorTabRule", Texture2D.whiteTexture, UiTheme.Line);
            menuGateFrame = LobbyMakeFrame(networkMenu, "EtgmDecorGateFrame", UiTheme.Border, UiTheme.Band, true);
            menuListFrame = LobbyMakeFrame(networkMenu, "EtgmDecorListFrame", UiTheme.Border, UiTheme.Band, true);
            menuDetailFrame = LobbyMakeFrame(networkMenu, "EtgmDecorDetailFrame", UiTheme.Border, UiTheme.Band, true);
            menuHeaderRule = LobbyImage(networkMenu, "EtgmDecorHeaderRule", Texture2D.whiteTexture, UiTheme.Line);
            menuSearchRing = LobbyImage(networkMenu, "EtgmDecorSearchRing", Texture2D.whiteTexture, UiTheme.Border);
            menuAddressRing = LobbyImage(networkMenu, "EtgmDecorAddressRing", Texture2D.whiteTexture, UiTheme.Border);
            menuRoomNameRing = LobbyImage(networkMenu, "EtgmDecorRoomNameRing", Texture2D.whiteTexture, UiTheme.Border);
            menuGate = LobbyImage(networkMenu, "EtgmDecorGate", LobbySprite("gate_0", false), Color.white);
            // 全部装饰都压在所有控件之下；先后顺序 = 页底 → 栏 → 黄铜线 → 面板 → 描边。
            List<dfControl> back = new List<dfControl> { menuBackdrop, menuTopBand, menuBottomBand,
                menuTopRule, menuBottomRule, menuTitleBar, menuDivider, menuTabRule };
            LobbyStackFrame(back, menuGateFrame);
            LobbyStackFrame(back, menuListFrame);
            LobbyStackFrame(back, menuDetailFrame);
            back.Add(menuHeaderRule);
            back.Add(menuSearchRing);
            back.Add(menuAddressRing);
            back.Add(menuRoomNameRing);
            LobbySendBack(back);
            menuSubtitle = CreateNetworkMenuLabel("EtgmPageSubtitle", 0, 22);
            menuFieldTitle = CreateNetworkMenuLabel("EtgmPageFieldTitle", 0, 28);
            menuVisibilityTitle = CreateNetworkMenuLabel("EtgmPageVisibility", 0, 28);
            menuFacts = CreateNetworkMenuLabel("EtgmPageFacts", 0, 160);
            menuFacts.WordWrap = true;
            menuGateCaption = CreateNetworkMenuLabel("EtgmPageGateCaption", 0, 36);
            menuGateCaption.TextAlignment = TextAlignment.Center;
            menuIpTab = CreateNetworkMenuButton("EtgmIpTab", 0, delegate { SetNetworkMenuView(NetworkMenuView.Choose); });
            menuRoomIdButton = CreateNetworkMenuButton("EtgmRoomIdJoin", 0,
                delegate { SetNetworkMenuView(NetworkMenuView.Join); });
            menuIpTab.Text = MenuText("DIRECT / RESUME", "直连 / 续档");
            menuRoomIdButton.Text = MenuText("JOIN BY ID / IP", "房间号 / IP 加入");
            EnsureMidRunJoinButton();
        }

        private void LayoutMenuPresentation()
        {
            if (networkMenu == null) return;
            EnsureMenuPresentation();
            Vector2 screen = networkMenu.GUIManager.GetScreenSize();
            float s = PanelLayoutScale(screen);
            float w = screen.x / s, h = screen.y / s;
            float screenScale = LobbyScreenScale(s, screen.y, Screen.height);
            lobbyBadgeSlot = LobbyBadgeSlot(w, h, screenScale);
            bool browser = networkMenuView == NetworkMenuView.SteamBrowser;
            bool create = networkMenuView == NetworkMenuView.SteamCreate;
            bool choose = networkMenuView == NetworkMenuView.Choose;
            bool board = networkMenuView == NetworkMenuView.Steam && TeamRoomOpen();
            bool join = networkMenuView == NetworkMenuView.Join || networkMenuView == NetworkMenuView.Connecting;
            networkMenu.RelativePosition = Vector3.zero;
            networkMenu.Size = screen;
            networkMenu.BringToFront();
            // 页底 + 顶/底栏；栏与页面之间各压一道黄铜细线（与结算页同款）。
            float rule = Mathf.Max(1f, Mathf.Round(2f * s));
            LobbyPlace(menuBackdrop, 0, 0, w, h, s);
            LobbyPlace(menuTopBand, 0, 0, w, 90, s);
            LobbyPlace(menuBottomBand, 0, h - 86, w, 86, s);
            LobbyPlaceRaw(menuTopRule, 0f, 90f * s, screen.x, rule);
            LobbyPlaceRaw(menuBottomRule, 0f, (h - 86f) * s, screen.x, rule);
            // 标题左侧一根黄铜竖条（结算页标题同款），标题与副标题随之右移 16。
            LobbyPlace(menuTitleBar, 36, 22, 4, 58, s);
            LobbyPlace(networkMenuTitle, 52, 20, 544, 36, s);
            LobbyLabelStyle(networkMenuTitle, 28);
            LobbyPlace(menuSubtitle, 54, 60, 614, 22, s);
            bool terminalNotice = !HasManualPeer && !hosting && !steamJoining && !string.IsNullOrEmpty(linkError);
            LobbyLabelStyle(menuSubtitle, terminalNotice ? 16 : 14);
            menuSubtitle.Color = terminalNotice ? LobbyCoral : LobbyMuted;
            menuSubtitle.Text = terminalNotice ? linkError
                : MenuText("STEAM + LAN HYBRID  /  MID-RUN JOIN READY", "STEAM + 局域网双通  /  支持中途加入");
            LobbyPlace(networkBackButton, w - 112, LobbyTopActionY(screenScale), 76, 44, s);
            // 右侧「集结前厅」面板：描边框住大门；房间页（四格大厅）与浏览页各有自己的版式，这里不画。
            LobbyPlaceFrame(menuGateFrame, w - 420, 118, 384, h - 238, s);
            LobbyShowFrame(menuGateFrame, !browser && !board);
            LobbyShowFrame(menuListFrame, browser);
            LobbyShowFrame(menuDetailFrame, browser);
            menuHeaderRule.IsVisible = browser;
            menuDivider.IsVisible = board;
            // 三个页签下方一道 Line 细线，当前页签的黄铜下划线压在它上面。
            LobbyPlaceRaw(menuTabRule, 36f * s, 146f * s, (w - 72f) * s, LobbyLine(s));
            menuTabRule.IsVisible = browser || choose;
            if (!browser) menuSearchRing.IsVisible = false;
            LobbyPlace(menuGate, w - 372, 188, 288, 288, s);
            LobbyPlace(menuGateCaption, w - 412, 494, 368, 36, s);
            menuGateCaption.Text = MenuText("ASSEMBLY FOYER", "集结前厅");
            LobbyHeading(menuGateCaption, 24);
            if (board)
            {
                networkMenuTitle.Text = MenuText("TEAM ROOM", "集结队伍");
                // #365（2026-10-29 实机看板）：房主自己看到「等待房主开始游戏」等于让自己等自己；房主一侧改成行动提示。
                menuGateCaption.Text = hosting && !IsClient
                    ? MenuText("START WHEN READY", "队员到齐后开始游戏")
                    : MenuText("WAITING FOR HOST", "等待房主开始游戏");
            }
            menuFieldTitle.IsVisible = create || join || choose;
            menuVisibilityTitle.IsVisible = create;
            menuFacts.IsVisible = create || choose;
            menuGateCaption.IsVisible = !browser;
            menuGate.IsVisible = true;
            menuIpTab.IsVisible = choose || browser;
            menuRoomIdButton.IsVisible = browser;
            networkSteamButton.IsVisible = false;
            // 浏览页 / IP 页顶部的三个页签：当前页签亮黄铜字 + 黄铜下划线。
            dfButton activeTab = null;
            if (choose || browser)
                activeTab = choose ? menuIpTab : directoryFriends ? networkSteamFriendsButton : networkSteamPublicButton;
            foreach (dfControl control in networkMenu.Controls)
            {
                dfButton button = control as dfButton;
                if (button != null)
                    LobbyButtonStyle(button, networkAddressInput.Atlas, "input-fill",
                        LobbyKindFor(button, browser, choose, board, activeTab));
            }
            networkBackButton.Tooltip = networkMenuView == NetworkMenuView.Connecting
                ? MenuText("Cancel", "取消连接") : MenuText("Back", "返回");
            LobbyButtonIcon(networkBackButton, "browser_back", true, true);
            LobbyPlace(menuIpTab, 340, 104, 152, 42, s);
            LobbyPlace(menuRoomIdButton, 36, h - 66, 260, 48, s);
            if (choose || browser)
            {
                networkMenuTitle.Text = MenuText("MULTIPLAYER", "联机大厅");
                networkSteamPublicButton.IsVisible = networkSteamFriendsButton.IsVisible = true;
                networkSteamPublicButton.IsEnabled = networkSteamFriendsButton.IsEnabled = true;
                networkSteamPublicButton.Text = MenuText("PUBLIC ROOMS", "公开房间");
                networkSteamFriendsButton.Text = MenuText("FRIENDS ROOMS", "好友房间");
                LobbyPlace(networkSteamPublicButton, 36, 104, 138, 42, s);
                LobbyPlace(networkSteamFriendsButton, 188, 104, 138, 42, s);
            }
            if (networkMidRunJoinButton != null && !board)
            {
                bool showPreHostMidRun = create || choose;
                networkMidRunJoinButton.IsVisible = showPreHostMidRun;
                if (showPreHostMidRun)
                {
                    bool busyCreate = create && steamLobby != null && steamLobby.Phase == SteamLobbyPhase.CreatingLobby;
                    networkMidRunJoinButton.IsEnabled = !busyCreate;
                    networkMidRunJoinButton.Text = MenuText("MID-RUN JOIN", "允许中途加入");
                }
            }
            string midRunSummary = allowMidRunJoin
                ? MenuText("On (Clear-room revive + gear catch-up)", "允许（清房复活 + 楼层补偿）")
                : MenuText("Off (Pre-run lobby only)", "关闭（仅开局前可加入）");
            if (choose)
            {
                menuFieldTitle.Text = MenuText("HOST / DIRECT & RESUME", "直连与续档");
                LobbyPlace(menuFieldTitle, 68, 192, 480, 36, s);
                LobbyHeading(menuFieldTitle, 24);
                networkHostButton.Text = MenuText("HOST ROOM", "创建联机房间");
                networkJoinButton.Text = MenuText("JOIN BY ID / IP", "房间号 / IP 加入");
                LobbyPlace(networkHostButton, 68, 246, 284, 58, s);
                LobbyPlace(networkJoinButton, 370, 246, 284, 58, s);
                LobbyButtonIcon(networkHostButton, "browser_create", true, false);
                LobbyButtonIcon(networkJoinButton, "browser_join", true, false);
                if (networkMidRunJoinButton != null && networkMidRunJoinButton.IsVisible)
                {
                    LobbyPlace(networkMidRunJoinButton, 68, 322, 260, 46, s);
                    LobbyButtonIcon(networkMidRunJoinButton,
                        allowMidRunJoin ? "browser_check_on" : "browser_check_off", true, false);
                }
                menuFacts.Text = MenuText(
                    "Transport      Auto Steam + LAN (offline LAN fallback)\nMax Players    4 players\nMid-Run Join   "
                        + midRunSummary + "\nTip            Use Create Room to customize Steam visibility",
                    "连接方式       仅局域网（IP / UDP）\n人数上限       4 人\n中途加入       " + midRunSummary
                        + "\n提示           Steam + 局域网双通请点「创建房间」");
                LobbyPlace(menuFacts, 68, 388, 660, 146, s);
                LobbyLabelStyle(menuFacts, 17);
                LobbyPlace(networkSteamCreateButton, w - 366, LobbyTopActionY(screenScale), 220, 44, s);
                LobbyButtonIcon(networkSteamCreateButton, "browser_create", true, false);
                LobbyPlace(networkReconnectButton, 68, 548, 280, 44, s);
                LobbyPlace(networkContinueHostButton, 370, 548, 280, 44, s);
                LobbyPlace(networkMenuStatus, 36, h - 64, w - 72, 48, s);
                LobbyLabelStyle(networkMenuStatus, 16);
            }
            if (create)
            {
                float formW = w - 540;
                menuFieldTitle.Text = MenuText("ROOM NAME", "房间名称");
                LobbyPlace(menuFieldTitle, 68, 134, formW, 28, s);
                LobbyHeading(menuFieldTitle, 22);
                LobbyPlace(networkSteamRoomNameInput, 68, 172, formW, 54, s);
                menuVisibilityTitle.Text = MenuText("VISIBILITY (STEAM + LAN HYBRID)", "房间可见性（默认 Steam + 局域网双通）");
                LobbyPlace(menuVisibilityTitle, 68, 246, formW, 28, s);
                LobbyHeading(menuVisibilityTitle, 22);
                LobbyPlace(networkSteamPublicButton, 68, 284, (formW - 12) / 2, 68, s);
                LobbyPlace(networkSteamFriendsButton, 80 + (formW - 12) / 2, 284, (formW - 12) / 2, 68, s);
                if (networkMidRunJoinButton != null && networkMidRunJoinButton.IsVisible)
                {
                    LobbyPlace(networkMidRunJoinButton, 68, 370, 260, 48, s);
                    LobbyButtonIcon(networkMidRunJoinButton,
                        allowMidRunJoin ? "browser_check_on" : "browser_check_off", true, false);
                }
                bool installRepair = steamAvailabilityReason == SteamGameBridge.InstallFailure;
                LobbyPlace(networkSteamStatus, 68, 430, formW, installRepair ? 140 : 48, s);
                LobbyLabelStyle(networkSteamStatus, 16);
                networkSteamStatus.WordWrap = true;
                menuFacts.IsVisible = !installRepair;
                menuFacts.Text = MenuText(
                    "Transport      Steam + LAN Hybrid\nMax Players    4 players  ·  Mode  Standard\nMid-Run Join   "
                        + midRunSummary + "\nChecksums      Verified on room creation",
                    "连接方式       Steam + 局域网双通道\n人数上限       4 人    ·    游戏模式       普通\n中途加入       "
                        + midRunSummary + "\n版本与内容     创建后自动校验");
                LobbyPlace(menuFacts, 68, 486, formW, 132, s);
                LobbyLabelStyle(menuFacts, 17);
                LobbyPlace(networkSteamCreateButton, w - 324, h - 66, 288, 48, s);
                networkSteamRoomNameInput.TextScale = LobbyTextScale(20f, networkSteamRoomNameInput.Font.FontSize,
                    LobbyPixelsPerUnit(networkSteamRoomNameInput));
                networkSteamRoomNameInput.Color = UiTheme.Backdrop;
                bool busy = steamLobby != null && steamLobby.Phase == SteamLobbyPhase.CreatingLobby;
                networkSteamFriendsButton.IsEnabled = !busy;
                networkSteamPublicButton.IsEnabled = !busy && SelectedSteamBackendKind() == SteamBackendKind.Sockets;
                networkSteamRoomNameInput.ReadOnly = busy;
                networkSteamPublicButton.Text = MenuText("PUBLIC", "公开");
                networkSteamFriendsButton.Text = MenuText("FRIENDS ONLY", "仅好友可见");
                LobbyButtonIcon(networkSteamPublicButton, "browser_public", true, false);
                LobbyButtonIcon(networkSteamFriendsButton, "browser_friends", true, false);
                LobbyButtonIcon(networkSteamCreateButton, "browser_create", true, false);
            }
            if (join)
            {
                menuFieldTitle.IsVisible = false;
                LobbyPlace(networkAddressLabel, 68, 160, w - 540, 32, s);
                LobbyHeading(networkAddressLabel, 20);
                LobbyPlace(networkAddressInput, 68, 210, w - 540, 56, s);
                networkAddressInput.TextScale = LobbyTextScale(20f, networkAddressInput.Font.FontSize,
                    LobbyPixelsPerUnit(networkAddressInput));
                bool repair = steamAvailabilityReason == SteamGameBridge.InstallFailure;
                LobbyPlace(networkSteamStatus, 68, 300, w - 540, repair ? 170 : 72, s);
                LobbyPlace(networkMenuStatus, 68, repair ? 480 : 384, w - 540, 130, s);
                LobbyLabelStyle(networkSteamStatus, 18);
                LobbyLabelStyle(networkMenuStatus, 18);
                networkMenuStatus.WordWrap = networkSteamStatus.WordWrap = true;
                LobbyPlace(networkConnectButton, w - 324, h - 66, 288, 48, s);
            }
            if (!browser && !create && !choose && !board && !join)
            {
                LobbyPlace(networkSteamStatus, 68, 142, w - 540, 120, s);
                LobbyLabelStyle(networkSteamStatus, 16);
                networkSteamStatus.WordWrap = true;
                LobbyPlace(networkSteamHostButton, 68, 270, w - 540, 52, s);
                LobbyPlace(networkSteamJoinButton, 68, 338, w - 540, 52, s);
                LobbyPlace(networkSteamBrowseButton, 68, 406, w - 540, 52, s);
            }
            if (choose || browser)
            {
                float underline = Mathf.Max(2f, Mathf.Round(3f * s));
                foreach (dfButton tab in new dfButton[] { menuIpTab, networkSteamPublicButton, networkSteamFriendsButton })
                {
                    dfTextureSprite line = tab.Find<dfTextureSprite>("EtgmTabLine");
                    if (line == null)
                    {
                        line = tab.AddControl<dfTextureSprite>();
                        line.name = "EtgmTabLine";
                        line.Texture = Texture2D.whiteTexture;
                        line.IsInteractive = line.CanFocus = false;
                    }
                    line.Color = UiTheme.Brass;
                    line.RelativePosition = new Vector3(0, tab.Height - underline, 0);
                    line.Size = new Vector2(tab.Width, underline);
                    line.IsVisible = tab == activeTab;
                    dfTextureSprite icon = tab.Find<dfTextureSprite>("EtgmActionIcon");
                    if (icon != null) icon.IsVisible = false;
                }
            }
            else foreach (dfButton tab in new dfButton[] { networkSteamPublicButton, networkSteamFriendsButton })
            {
                dfTextureSprite line = tab.Find<dfTextureSprite>("EtgmTabLine");
                if (line != null) line.IsVisible = false;
                dfTextureSprite icon = tab.Find<dfTextureSprite>("EtgmActionIcon");
                if (icon != null) icon.IsVisible = true;
            }
            LobbySyncRing(menuAddressRing, networkAddressInput, s);
            LobbySyncRing(menuRoomNameRing, networkSteamRoomNameInput, s);
            MatchMenuLayer(networkMenu);
        }
    }
}
