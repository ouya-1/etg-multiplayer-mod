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

        private void BuildFoyerPresentation()
        {
            foyerGateArt = LobbyImage(foyerLobbyPanel, "EtgmFoyerGate", LobbySprite("gate_0", false), Color.white);
            foyerFlagLeft = LobbyImage(foyerLobbyPanel, "EtgmFoyerFlagLeft", LobbySprite("flag", false), Color.white);
            foyerFlagRight = LobbyImage(foyerLobbyPanel, "EtgmFoyerFlagRight", LobbySprite("flag", false), Color.white);
            foyerLanternLeft = LobbyImage(foyerLobbyPanel, "EtgmFoyerLanternLeft", LobbySprite("lantern_0", false), Color.white);
            foyerLanternRight = LobbyImage(foyerLobbyPanel, "EtgmFoyerLanternRight", LobbySprite("lantern_0", false), Color.white);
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
            for (int i = 0; i < 4; i++)
            {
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
                foyerRowLines[i] = LobbyImage(foyerLobbyPanel, "EtgmFoyerRowLine" + i, Texture2D.whiteTexture,
                    new Color32(58, 75, 63, 255));
            }
            foyerPresentationSize = Vector2.zero;
        }

        private void LayoutFoyerPresentation(float w, float h, float s)
        {
            float sceneW = w - 320;
            LobbyPlace(foyerGateArt, sceneW / 2 - 144, 100, 288, 288, s);
            LobbyPlace(foyerFlagLeft, sceneW / 2 - 300, 106, 64, 128, s);
            LobbyPlace(foyerFlagRight, sceneW / 2 + 236, 106, 64, 128, s);
            LobbyPlace(foyerLanternLeft, sceneW / 2 - 204, 176, 32, 64, s);
            LobbyPlace(foyerLanternRight, sceneW / 2 + 172, 176, 32, 64, s);
            LobbyPlace(foyerTeamHeading, w - 292, 112, 220, 30, s);
            LobbyLabelStyle(foyerTeamHeading, 22);
            LobbyPlace(foyerSubtitle, 36, 60, 500, 22, s);
            LobbyLabelStyle(foyerSubtitle, 12);
            foyerSubtitle.Color = LobbyMuted;
            for (int i = 0; i < 4; i++)
            {
                float x = sceneW / 2 + (i - 1.5f) * 136;
                float y = 460 + (i == 1 || i == 2 ? 36 : 0);
                LobbyPlace(foyerPlinths[i], x - 60, y, 120, 60, s);
                LobbyPlace(foyerStageNames[i], x - 66, y + 58, 132, 26, s);
                LobbyLabelStyle(foyerStageNames[i], 14);
                float row = 158 + i * 90;
                LobbyPlace(foyerRoles[i], w - 226, row + 27, 166, 22, s);
                LobbyLabelStyle(foyerRoles[i], 13);
                foyerRoles[i].Color = LobbyMuted;
                LobbyPlace(foyerPings[i], w - 108, row + 52, 78, 22, s);
                LobbyLabelStyle(foyerPings[i], 12);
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
                foyerLanternLeft, foyerLanternRight, foyerTeamHeading })
                c.IsVisible = visible;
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
                foyerPlinths[i].IsVisible = foyerStageNames[i].IsVisible = foyerRowLines[i].IsVisible = visible;
                foyerActors[i].IsVisible = foyerPortraits[i].IsVisible = visible && present && body != null;
                foyerRoles[i].IsVisible = foyerPings[i].IsVisible = visible;
                foyerRoles[i].Text = present ? (i == 0 ? "房主" : "队员") + (self ? " · 你" : "") : "开放席位";
                foyerPings[i].Text = present ? LobbyLatencyText(i, self).Trim() : "";
                foyerStageNames[i].Text = present ? FitLobbyLabel(foyerStageNames[i], foyerLobbyNames[i].Text) : "空位";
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
