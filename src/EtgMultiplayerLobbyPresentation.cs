using System;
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

    // Keep tk2d's actual UV orientation, including rotated atlas entries. No
    // game textures are copied or exported by this presentation-only control.
    public sealed class LobbyActorSprite : dfTextureSprite
    {
        private tk2dSpriteDefinition definition;

        public void SetBody(tk2dBaseSprite body)
        {
            tk2dSpriteDefinition next = body == null || body.Collection == null
                || body.spriteId < 0 || body.spriteId >= body.Collection.spriteDefinitions.Length
                ? null : body.Collection.spriteDefinitions[body.spriteId];
            if (next == null || next.material == null || next.uvs == null || next.uvs.Length < 4)
            {
                Texture = null;
                definition = null;
                return;
            }
            Texture = next.material.mainTexture;
            if (definition != next) { definition = next; Invalidate(); }
        }

        public Vector2 FrameSize
        {
            get
            {
                if (definition == null) return new Vector2(24f, 32f);
                Vector3 extent = definition.position3 - definition.position0;
                return new Vector2(Mathf.Max(0.01f, Mathf.Abs(extent.x)),
                    Mathf.Max(0.01f, Mathf.Abs(extent.y)));
            }
        }

        protected override void rebuildUV(dfRenderData buffer)
        {
            if (definition == null) { base.rebuildUV(buffer); return; }
            buffer.UV.Add(definition.uvs[2]);
            buffer.UV.Add(definition.uvs[3]);
            buffer.UV.Add(definition.uvs[1]);
            buffer.UV.Add(definition.uvs[0]);
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private static readonly Color32 LobbyInk = new Color32(232, 232, 220, 255);
        private static readonly Color32 LobbyMuted = new Color32(156, 169, 162, 255);
        private static readonly Color32 LobbyGreen = new Color32(136, 204, 167, 255);
        private static readonly Color32 LobbyCoral = new Color32(221, 130, 119, 255);
        private dfTextureSprite menuBackdrop, menuTopBand, menuBottomBand, menuDivider, menuGate;
        private dfLabel menuSubtitle, menuFieldTitle, menuVisibilityTitle, menuFacts, menuGateCaption;
        private dfButton menuIpTab, menuRoomIdButton;

        private static void LobbyPlace(dfControl control, float x, float y, float w, float h, float s)
        {
            if (control == null) return;
            control.RelativePosition = new Vector3(x * s, y * s, 0f);
            control.Size = new Vector2(w * s, h * s);
        }

        private static void LobbyLabelStyle(dfLabel label, float pixels)
        {
            label.TextScaleMode = dfTextScaleMode.None;
            label.TextScale = pixels / Mathf.Max(1, label.Font == null ? 16 : label.Font.FontSize);
            label.Color = LobbyInk;
            label.Shadow = false;
            label.WordWrap = false;
            label.AutoSize = false;
            label.IsInteractive = label.CanFocus = false;
            label.ProcessMarkup = false;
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
            icon.Color = button.IsEnabled ? Color.white : new Color(0.6f, 0.65f, 0.6f, 1);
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
            button.HoverBackgroundColor = button.FocusBackgroundColor = new Color32(48, 66, 54, 255);
        }

        private static void LobbyButtonStyle(dfButton button, dfAtlas atlas, string fill)
        {
            dfTextureSprite icon = button.Find<dfTextureSprite>("EtgmActionIcon");
            if (icon != null) icon.IsVisible = false;
            button.Atlas = atlas;
            button.BackgroundSprite = button.HoverSprite = button.PressedSprite
                = button.FocusSprite = button.DisabledSprite = fill;
            button.NormalBackgroundColor = new Color32(43, 68, 54, 255);
            button.HoverBackgroundColor = button.FocusBackgroundColor = new Color32(65, 94, 74, 255);
            button.PressedBackgroundColor = new Color32(31, 49, 38, 255);
            button.DisabledColor = new Color32(43, 52, 46, 255);
            button.TextColor = button.HoverTextColor = button.FocusTextColor = button.PressedTextColor = LobbyInk;
            button.DisabledTextColor = LobbyMuted;
            button.TextScaleMode = dfTextScaleMode.None;
            button.TextScale = 18f / Mathf.Max(1, button.Font == null ? 16 : button.Font.FontSize);
            button.Padding = new RectOffset(12, 12, 0, 0);
            button.TextAlignment = TextAlignment.Center;
            button.VerticalAlignment = dfVerticalAlignment.Middle;
            button.Shadow = false;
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

        private void EnsureMenuPresentation()
        {
            if (menuBackdrop != null) return;
            menuBackdrop = LobbyImage(networkMenu, "EtgmDecorBackground", Texture2D.whiteTexture,
                new Color32(29, 42, 34, 255));
            menuTopBand = LobbyImage(networkMenu, "EtgmDecorTop", Texture2D.whiteTexture,
                new Color32(17, 26, 22, 255));
            menuBottomBand = LobbyImage(networkMenu, "EtgmDecorBottom", Texture2D.whiteTexture,
                new Color32(17, 26, 22, 255));
            menuDivider = LobbyImage(networkMenu, "EtgmDecorDivider", Texture2D.whiteTexture,
                new Color32(78, 92, 86, 255));
            menuGate = LobbyImage(networkMenu, "EtgmDecorGate", LobbySprite("gate_0", false), Color.white);
            menuBottomBand.SendToBack();
            menuTopBand.SendToBack();
            menuBackdrop.SendToBack();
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
            menuIpTab.Text = "IP 直连";
            menuRoomIdButton.Text = "房间号加入";
        }

        private void LayoutMenuPresentation()
        {
            if (networkMenu == null) return;
            EnsureMenuPresentation();
            Vector2 screen = networkMenu.GUIManager.GetScreenSize();
            float s = PanelLayoutScale(screen);
            float w = screen.x / s, h = screen.y / s;
            networkMenu.RelativePosition = Vector3.zero;
            networkMenu.Size = screen;
            networkMenu.BringToFront();
            LobbyPlace(menuBackdrop, 0, 0, w, h, s);
            LobbyPlace(menuTopBand, 0, 0, w, 90, s);
            LobbyPlace(menuBottomBand, 0, h - 86, w, 86, s);
            LobbyPlace(networkMenuTitle, 36, 20, 560, 36, s);
            LobbyLabelStyle(networkMenuTitle, 28);
            LobbyPlace(menuSubtitle, 38, 60, 630, 22, s);
            bool terminalNotice = !HasManualPeer && !hosting && !steamJoining && !string.IsNullOrEmpty(linkError);
            LobbyLabelStyle(menuSubtitle, terminalNotice ? 16 : 12);
            menuSubtitle.Color = terminalNotice ? LobbyCoral : LobbyMuted;
            menuSubtitle.Text = terminalNotice ? linkError : "ENTER THE GUNGEON  /  MULTIPLAYER";
            LobbyPlace(networkBackButton, w - 112, 22, 76, 44, s);
            LobbyPlace(menuDivider, w - 420, 118, 1, h - 238, s);
            LobbyPlace(menuGate, w - 354, 188, 288, 288, s);
            LobbyPlace(menuGateCaption, w - 394, 494, 368, 36, s);
            menuGateCaption.Text = "集结前厅";
            LobbyLabelStyle(menuGateCaption, 24);
            bool browser = networkMenuView == NetworkMenuView.SteamBrowser;
            bool create = networkMenuView == NetworkMenuView.SteamCreate;
            bool choose = networkMenuView == NetworkMenuView.Choose;
            bool board = networkMenuView == NetworkMenuView.Steam && TeamRoomOpen();
            bool join = networkMenuView == NetworkMenuView.Join || networkMenuView == NetworkMenuView.Connecting;
            if (board)
            {
                networkMenuTitle.Text = "集结队伍";
                menuGateCaption.Text = "等待房主开始游戏";
            }
            menuFieldTitle.IsVisible = create || join || choose;
            menuVisibilityTitle.IsVisible = create;
            menuFacts.IsVisible = create || choose;
            menuGateCaption.IsVisible = !browser;
            menuGate.IsVisible = true;
            menuDivider.IsVisible = true;
            menuIpTab.IsVisible = choose || browser;
            menuRoomIdButton.IsVisible = browser;
            networkSteamButton.IsVisible = false;
            foreach (dfControl control in networkMenu.Controls)
            {
                dfButton button = control as dfButton;
                if (button != null) LobbyButtonStyle(button, networkAddressInput.Atlas, "input-fill");
            }
            networkBackButton.Tooltip = networkMenuView == NetworkMenuView.Connecting ? "取消连接" : "返回";
            LobbyButtonIcon(networkBackButton, "browser_back", true, true);
            LobbyQuietButton(networkBackButton);
            LobbyPlace(menuIpTab, 340, 104, 138, 42, s);
            LobbyPlace(menuRoomIdButton, 36, h - 66, 240, 48, s);
            if (choose || browser)
            {
                networkMenuTitle.Text = "联机大厅";
                networkSteamPublicButton.IsVisible = networkSteamFriendsButton.IsVisible = true;
                networkSteamPublicButton.IsEnabled = networkSteamFriendsButton.IsEnabled = true;
                networkSteamPublicButton.Text = "公开房间";
                networkSteamFriendsButton.Text = "好友房间";
                LobbyPlace(networkSteamPublicButton, 36, 104, 138, 42, s);
                LobbyPlace(networkSteamFriendsButton, 188, 104, 138, 42, s);
                LobbyQuietButton(networkSteamPublicButton);
                LobbyQuietButton(networkSteamFriendsButton);
                LobbyQuietButton(menuIpTab);
            }
            if (choose)
            {
                menuFieldTitle.Text = "IP 直连";
                LobbyPlace(menuFieldTitle, 68, 204, 480, 36, s);
                LobbyLabelStyle(menuFieldTitle, 24);
                networkHostButton.Text = "创建 IP 房间";
                networkJoinButton.Text = "加入 IP 房间";
                LobbyPlace(networkHostButton, 68, 266, 284, 60, s);
                LobbyPlace(networkJoinButton, 370, 266, 284, 60, s);
                LobbyButtonIcon(networkHostButton, "browser_create", true, false);
                LobbyButtonIcon(networkJoinButton, "browser_join", true, false);
                menuFacts.Text = "人数上限       4 人\n\n游戏模式       普通\n\n连接方式       IP / UDP";
                LobbyPlace(menuFacts, 68, 366, 620, 160, s);
                LobbyLabelStyle(menuFacts, 18);
                LobbyPlace(networkReconnectButton, 68, 548, 280, 44, s);
                LobbyPlace(networkContinueHostButton, 370, 548, 280, 44, s);
                LobbyPlace(networkMenuStatus, 36, h - 64, w - 72, 48, s);
                LobbyLabelStyle(networkMenuStatus, 16);
            }
            if (create)
            {
                float formW = w - 540;
                menuFieldTitle.Text = "房间名称";
                LobbyPlace(menuFieldTitle, 68, 140, formW, 30, s);
                LobbyPlace(networkSteamRoomNameInput, 68, 182, formW, 56, s);
                menuVisibilityTitle.Text = "房间可见性";
                LobbyPlace(menuVisibilityTitle, 68, 274, formW, 30, s);
                LobbyPlace(networkSteamPublicButton, 68, 316, (formW - 12) / 2, 76, s);
                LobbyPlace(networkSteamFriendsButton, 80 + (formW - 12) / 2, 316, (formW - 12) / 2, 76, s);
                LobbyPlace(networkSteamStatus, 68, 410, formW, 48, s);
                LobbyLabelStyle(networkSteamStatus, 16);
                menuFacts.Text = "人数上限       4 人\n\n游戏模式       普通\n\n版本与内容     创建后校验";
                LobbyPlace(menuFacts, 68, 472, formW, 140, s);
                LobbyLabelStyle(menuFacts, 18);
                LobbyPlace(networkSteamCreateButton, w - 324, h - 66, 288, 48, s);
                networkSteamRoomNameInput.TextScale = 20f / Mathf.Max(1, networkSteamRoomNameInput.Font.FontSize);
                networkSteamRoomNameInput.Color = new Color32(17, 26, 22, 255);
                bool busy = steamLobby != null && steamLobby.Phase == SteamLobbyPhase.CreatingLobby;
                networkSteamPublicButton.IsEnabled = networkSteamFriendsButton.IsEnabled = !busy;
                networkSteamRoomNameInput.ReadOnly = busy;
                networkSteamPublicButton.Text = "公开";
                networkSteamFriendsButton.Text = "仅好友可见";
                networkSteamPublicButton.NormalBackgroundColor = steamRoomVisibility == SteamRoomVisibility.Public
                    ? new Color32(60, 88, 66, 255) : new Color32(34, 52, 41, 255);
                networkSteamFriendsButton.NormalBackgroundColor = steamRoomVisibility == SteamRoomVisibility.Friends
                    ? new Color32(60, 88, 66, 255) : new Color32(34, 52, 41, 255);
                LobbyButtonIcon(networkSteamPublicButton, "browser_public", true, false);
                LobbyButtonIcon(networkSteamFriendsButton, "browser_friends", true, false);
                LobbyButtonIcon(networkSteamCreateButton, "browser_create", true, false);
            }
            if (join)
            {
                menuFieldTitle.IsVisible = false;
                LobbyPlace(networkAddressLabel, 68, 160, w - 540, 32, s);
                LobbyLabelStyle(networkAddressLabel, 20);
                LobbyPlace(networkAddressInput, 68, 210, w - 540, 56, s);
                networkAddressInput.TextScale = 20f / Mathf.Max(1, networkAddressInput.Font.FontSize);
                LobbyPlace(networkSteamStatus, 68, 300, w - 540, 72, s);
                LobbyPlace(networkMenuStatus, 68, 384, w - 540, 130, s);
                LobbyLabelStyle(networkSteamStatus, 18);
                LobbyLabelStyle(networkMenuStatus, 18);
                networkMenuStatus.WordWrap = networkSteamStatus.WordWrap = true;
                LobbyPlace(networkConnectButton, w - 324, h - 66, 288, 48, s);
            }
            if (!browser && !create && !choose && !board && !join)
            {
                LobbyPlace(networkSteamStatus, 68, 142, w - 540, 92, s);
                LobbyPlace(networkSteamHostButton, 68, 270, w - 540, 52, s);
                LobbyPlace(networkSteamJoinButton, 68, 338, w - 540, 52, s);
                LobbyPlace(networkSteamBrowseButton, 68, 406, w - 540, 52, s);
            }
            if (choose || browser)
            {
                dfButton active = choose ? menuIpTab : directoryFriends ? networkSteamFriendsButton : networkSteamPublicButton;
                active.TextColor = LobbyGreen;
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
                    line.Color = LobbyGreen;
                    line.RelativePosition = new Vector3(0, tab.Height - 2, 0);
                    line.Size = new Vector2(tab.Width, 2);
                    line.IsVisible = tab == active;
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
            MatchMenuLayer(networkMenu);
        }
    }
}
