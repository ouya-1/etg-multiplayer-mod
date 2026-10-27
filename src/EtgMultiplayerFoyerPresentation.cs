using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private dfTextureSprite foyerGateArt, foyerFlagLeft, foyerFlagRight, foyerLanternLeft, foyerLanternRight;
        private dfTextureSprite[] foyerPlinths, foyerRowLines;
        private LobbyActorSprite[] foyerActors, foyerPortraits;
        private dfLabel[] foyerRoles, foyerPings, foyerStageNames;
        private dfLabel foyerTeamHeading, foyerSubtitle;
        private Vector2 foyerPresentationSize;
        // 「黄铜与暗紫」装饰：顶/底栏旁的黄铜细线、侧栏分隔线、标题竖条、中央提示底板，
        // 以及右侧四张队员卡（卡 = SurfaceRaised 底 + Border 描边，本机玩家黄铜描边；
        // 顶上槽位色条；状态标签 = 实心底色 + 深色字：已准备薄荷、未准备 Faint、重连保留天蓝）。
        private dfTextureSprite foyerTopRule, foyerBottomRule, foyerSideRule, foyerRulesRule, foyerTitleBar;
        private LobbyFrame foyerNoticePlate;
        private LobbyFrame[] foyerCards;
        private dfTextureSprite[] foyerCardStrips, foyerChips;

        private void BuildFoyerPresentation()
        {
            foyerGateArt = LobbyImage(foyerLobbyPanel, "EtgmFoyerGate", LobbySprite("gate_0", false), Color.white);
            foyerFlagLeft = LobbyImage(foyerLobbyPanel, "EtgmFoyerFlagLeft", LobbySprite("flag", false), Color.white);
            foyerFlagRight = LobbyImage(foyerLobbyPanel, "EtgmFoyerFlagRight", LobbySprite("flag", false), Color.white);
            foyerLanternLeft = LobbyImage(foyerLobbyPanel, "EtgmFoyerLanternLeft", LobbySprite("lantern_0", false), Color.white);
            foyerLanternRight = LobbyImage(foyerLobbyPanel, "EtgmFoyerLanternRight", LobbySprite("lantern_0", false), Color.white);
            foyerTitleBar = LobbyImage(foyerLobbyPanel, "EtgmFoyerTitleBar", Texture2D.whiteTexture, UiTheme.Brass);
            foyerTopRule = LobbyImage(foyerLobbyPanel, "EtgmFoyerTopRule", Texture2D.whiteTexture, LobbyRule);
            foyerBottomRule = LobbyImage(foyerLobbyPanel, "EtgmFoyerBottomRule", Texture2D.whiteTexture, LobbyRule);
            foyerSideRule = LobbyImage(foyerLobbyPanel, "EtgmFoyerSideRule", Texture2D.whiteTexture, UiTheme.Border);
            foyerRulesRule = LobbyImage(foyerLobbyPanel, "EtgmFoyerRulesRule", Texture2D.whiteTexture, UiTheme.Line);
            // 中央提示（出发倒计时 / 等待队员…）直接压在场景上，给它一块半透明深紫底板托住。
            foyerNoticePlate = LobbyMakeFrame(foyerLobbyPanel, "EtgmFoyerNoticePlate", UiTheme.Border,
                UiTheme.WithAlpha(UiTheme.Surface, 0.94f), false);
            foyerTeamHeading = AddFoyerLabel("EtgmFoyerTeam");
            foyerTeamHeading.Text = "队伍";
            foyerSubtitle = AddFoyerLabel("EtgmFoyerSubtitle");
            foyerSubtitle.Text = "ENTER THE GUNGEON  /  MULTIPLAYER";
            foyerPlinths = new dfTextureSprite[4];
            foyerRowLines = new dfTextureSprite[4];
            foyerActors = new LobbyActorSprite[4];
            foyerPortraits = new LobbyActorSprite[4];
            foyerRoles = new dfLabel[4];
            foyerPings = new dfLabel[4];
            foyerStageNames = new dfLabel[4];
            foyerCards = new LobbyFrame[4];
            foyerCardStrips = new dfTextureSprite[4];
            foyerChips = new dfTextureSprite[4];
            for (int i = 0; i < 4; i++)
            {
                // 卡片先建，后面的头像 / 文字 / 状态图标都叠在它上面。
                foyerCards[i] = LobbyMakeFrame(foyerLobbyPanel, "EtgmFoyerCard" + i, UiTheme.Border,
                    UiTheme.SurfaceRaised, true);
                foyerCardStrips[i] = LobbyImage(foyerLobbyPanel, "EtgmFoyerCardStrip" + i,
                    Texture2D.whiteTexture, UiTheme.Border);
                foyerChips[i] = LobbyImage(foyerLobbyPanel, "EtgmFoyerChip" + i, Texture2D.whiteTexture, UiTheme.Faint);
                foyerPlinths[i] = LobbyImage(foyerLobbyPanel, "EtgmFoyerPlinth" + i, LobbySprite("plinth_empty", false), Color.white);
                foyerActors[i] = foyerLobbyPanel.AddControl<LobbyActorSprite>();
                foyerPortraits[i] = foyerLobbyPanel.AddControl<LobbyActorSprite>();
                foyerActors[i].IsInteractive = foyerActors[i].CanFocus = false;
                foyerPortraits[i].IsInteractive = foyerPortraits[i].CanFocus = false;
                foyerActors[i].name = "EtgmFoyerActor" + i;
                foyerPortraits[i].name = "EtgmFoyerPortrait" + i;
                foyerRoles[i] = AddFoyerLabel("EtgmFoyerRole" + i);
                foyerPings[i] = AddFoyerLabel("EtgmFoyerPing" + i);
                foyerStageNames[i] = AddFoyerLabel("EtgmFoyerStageName" + i);
                foyerStageNames[i].TextAlignment = TextAlignment.Center;
                // 卡片之间已经有间隙，不再需要行分隔线（保留控件，始终隐藏）。
                foyerRowLines[i] = LobbyImage(foyerLobbyPanel, "EtgmFoyerRowLine" + i, Texture2D.whiteTexture,
                    UiTheme.Line);
            }
            foyerPresentationSize = Vector2.zero;
        }

        private void LayoutFoyerPresentation(float w, float h, float s)
        {
            float sceneW = w - 320;
            // 顶栏下沿 / 底栏上沿各一道黄铜细线，侧栏左沿一道 Border 线（与结算页同款）。
            float rule = Mathf.Max(1f, Mathf.Round(2f * s));
            LobbyPlaceRaw(foyerTopRule, 0f, 90f * s, w * s, rule);
            LobbyPlaceRaw(foyerBottomRule, 0f, (h - 86f) * s, w * s, rule);
            LobbyPlaceRaw(foyerSideRule, (w - 320f) * s, 90f * s + rule, LobbyLine(s), (h - 176f) * s - rule);
            LobbyPlace(foyerRulesRule, w - 304, 514, 284, 1, s);
            LobbyPlace(foyerTitleBar, 36, 22, 4, 58, s);
            LobbyPlace(foyerGateArt, sceneW / 2 - 144, 100, 288, 288, s);
            LobbyPlace(foyerFlagLeft, sceneW / 2 - 300, 106, 64, 128, s);
            LobbyPlace(foyerFlagRight, sceneW / 2 + 236, 106, 64, 128, s);
            LobbyPlace(foyerLanternLeft, sceneW / 2 - 204, 176, 32, 64, s);
            LobbyPlace(foyerLanternRight, sceneW / 2 + 172, 176, 32, 64, s);
            LobbyPlaceFrame(foyerNoticePlate, sceneW / 2 - 172, 360, 344, 46, s);
            LobbyPlace(foyerTeamHeading, w - 292, 112, 220, 30, s);
            LobbyHeading(foyerTeamHeading, 22);
            LobbyPlace(foyerSubtitle, 52, 60, 484, 22, s);
            LobbyLabelStyle(foyerSubtitle, 14);
            foyerSubtitle.Color = LobbyMuted;
            for (int i = 0; i < 4; i++)
            {
                float x = sceneW / 2 + (i - 1.5f) * 136;
                float y = 460 + (i == 1 || i == 2 ? 36 : 0);
                LobbyPlace(foyerPlinths[i], x - 60, y, 120, 60, s);
                LobbyPlace(foyerStageNames[i], x - 66, y + 58, 132, 26, s);
                LobbyLabelStyle(foyerStageNames[i], 14);
                LobbyLabelShadow(foyerStageNames[i]);
                float row = 158 + i * 90;
                // 队员卡：x = 侧栏左沿内缩 16，宽 284；卡内文字沿用原来的行位。
                LobbyPlaceFrame(foyerCards[i], w - 304, row - 8, 284, 86, s);
                float unit = LobbyLine(s);
                LobbyPlaceRaw(foyerCardStrips[i], (w - 304) * s + 4f * unit, (row - 8) * s + 4f * unit,
                    284f * s - 8f * unit, 4f * unit);
                LobbyPlace(foyerChips[i], w - 208, row + 52, 96, 22, s);
                LobbyPlace(foyerRoles[i], w - 226, row + 27, 166, 22, s);
                LobbyLabelStyle(foyerRoles[i], 14);
                foyerRoles[i].Color = LobbyMuted;
                LobbyPlace(foyerPings[i], w - 108, row + 52, 78, 22, s);
                LobbyLabelStyle(foyerPings[i], 14);
                foyerPings[i].Color = LobbyMuted;
                foyerPings[i].TextAlignment = TextAlignment.Right;
                LobbyPlace(foyerRowLines[i], w - 292, row + 84, 264, 1, s);
            }
        }

        private static void PlaceLobbyActor(LobbyActorSprite actor, float x, float feet, float width, float height, float s)
        {
            Vector2 frame = actor.FrameSize;
            float fit = Mathf.Min(width / frame.x, height / frame.y);
            LobbyPlace(actor, x - frame.x * fit / 2, feet - frame.y * fit, frame.x * fit, frame.y * fit, s);
        }

        private void UpdateFoyerPresentation()
        {
            bool visible = !foyerLobbyCollapsed;
            float s = foyerLobbyLayoutScale;
            float w = foyerLobbyPanel.Width / s, sceneW = w - 320;
            foreach (dfControl c in new dfControl[] { foyerGateArt, foyerFlagLeft, foyerFlagRight,
                foyerLanternLeft, foyerLanternRight, foyerTeamHeading, foyerSideRule, foyerRulesRule })
                c.IsVisible = visible;
            LobbyShowFrame(foyerNoticePlate, visible);
            // Countdown is not a commit: the closed gate remains closed throughout.
            foyerLanternLeft.Texture = foyerLanternRight.Texture =
                LobbySprite("lantern_" + ((int)(Time.unscaledTime * 6) & 3), false);
            for (int i = 0; i < 4; i++)
            {
                bool present = (lobbyMembers & (1 << i)) != 0;
                bool self = i == (IsClient ? mySlot : 0);
                bool held = (lobbyHoldMask & (1 << i)) != 0;
                bool ready = (lobbyReady & (1 << i)) != 0;
                tk2dBaseSprite body = null;
                if (self && GameManager.Instance.PrimaryPlayer != null) body = GameManager.Instance.PrimaryPlayer.sprite;
                else
                {
                    GameObject ghost;
                    if (ghosts.TryGetValue(i, out ghost) && ghost != null) body = BodySpriteFor(i, ghost);
                }
                foyerActors[i].SetBody(present ? body : null);
                foyerPortraits[i].SetBody(present ? body : null);
                foyerPlinths[i].Texture = LobbySprite(held ? "plinth_reconnect"
                    : ready ? "plinth_ready" : present ? "plinth_joined" : "plinth_empty", false);
                float x = sceneW / 2 + (i - 1.5f) * 136;
                float feet = 476 + (i == 1 || i == 2 ? 36 : 0);
                PlaceLobbyActor(foyerActors[i], x, feet, 70, 88, s);
                PlaceLobbyActor(foyerPortraits[i], w - 264, 158 + i * 90 + 66, 42, 58, s);
                foyerPlinths[i].IsVisible = foyerStageNames[i].IsVisible = visible;
                foyerRowLines[i].IsVisible = false;
                // 队员卡：本机玩家黄铜描边；空位压成更暗的底；槽位色条与状态标签随状态变色。
                LobbyShowFrame(foyerCards[i], visible);
                LobbyFrameColors(foyerCards[i], present && self ? UiTheme.Brass : UiTheme.Border,
                    present ? UiTheme.SurfaceRaised : UiTheme.Surface);
                foyerCardStrips[i].IsVisible = visible;
                foyerCardStrips[i].Color = present ? UiTheme.WithAlpha(SlotColor(i), held ? 0.4f : 1f)
                    : (Color)UiTheme.Line;
                foyerChips[i].IsVisible = visible && present;
                foyerChips[i].Color = held ? LobbySky : ready ? LobbyMint : LobbyFaint;
                foyerActors[i].IsVisible = foyerPortraits[i].IsVisible = visible && present && body != null;
                foyerRoles[i].IsVisible = foyerPings[i].IsVisible = visible;
                foyerRoles[i].Text = present ? (i == 0 ? "房主" : "队员") + (self ? " · 你" : "") : "开放席位";
                foyerPings[i].Text = present ? LobbyLatencyText(i, self).Trim() : "";
                foyerStageNames[i].Text = present ? FitLobbyLabel(foyerStageNames[i], foyerLobbyNames[i].Text) : "空位";
                foyerStageNames[i].Color = !present ? LobbyMuted : self ? LobbyGreen : LobbyInk;
            }
            foyerLobbyCharacterButton.IsVisible = visible;
            foyerLobbyRulesButton.IsVisible = visible && hosting && !IsClient;
            foyerLobbyStartButton.IsVisible = true;
            if (IsClient) { foyerLobbyStartButton.IsEnabled = false; foyerLobbyStartButton.Text = "等待房主出发"; }
            else if (lobbyStage == 0 && !foyerLobbyStartButton.IsEnabled) foyerLobbyStartButton.Text = "等待全员准备";
            foyerLobbyNotice.Text = lobbyStage == 2 ? "出发倒计时  " + lobbySeconds
                : lobbyStage == 1 ? "正在确认队员" : foyerLobbyStartButton.IsEnabled ? "队伍已就绪" : "等待队员准备";
            foyerLobbyTitle.Text = "集结前厅";
            foyerLobbyStatus.Text = (SteamHasLobby ? "Steam 房间" : "IP 直连")
                + "   " + CountLobbyMembers(lobbyMembers) + " / 4";
        }
    }
}
