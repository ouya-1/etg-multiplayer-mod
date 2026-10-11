using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private GUIStyle teamSettlementText, teamSettlementButton;

        private void TeamSettlementLabel(Rect rect, string text, float pixels, Color color,
            TextAnchor alignment, float scale, Vector2 origin)
        {
            if (teamSettlementText == null) teamSettlementText = new GUIStyle(GUI.skin.label);
            teamSettlementText.fontSize = Mathf.Max(9, Mathf.RoundToInt(pixels * scale));
            teamSettlementText.normal.textColor = color;
            teamSettlementText.alignment = alignment;
            teamSettlementText.wordWrap = false;
            teamSettlementText.clipping = TextClipping.Clip;
            GUI.Label(new Rect(origin.x + rect.x * scale, origin.y + rect.y * scale,
                rect.width * scale, rect.height * scale), new GUIContent(text, text), teamSettlementText);
        }

        // Stats snapshots intentionally contain all reserved slots. An empty record is
        // not a participant; keep disconnected identities, but don't render vacant P3/P4.
        private bool TeamSettlementParticipant(SettlementViewRow row)
        {
            if (row == null) return false;
            PlayerRunStats stats = RowStatsOf(row);
            return row.present || (stats != null && stats.participantId != System.Guid.Empty);
        }

        private void DrawTeamSettlement(SettlementViewModel view)
        {
            if (view == null) return;
            float s = PanelLayoutScale(new Vector2(Screen.width, Screen.height));
            Vector2 origin = new Vector2((Screen.width - 1280f * s) / 2f, (Screen.height - 720f * s) / 2f);
            Color before = GUI.color;
            GUI.color = new Color32(16, 24, 24, 255);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = before;
            bool victory = settlementReason == 2 || victorySettlementRequested;
            TeamSettlementLabel(new Rect(36, 26, 620, 44), victory ? "\u5730\u7262\u5df2\u7834" : "\u672c\u5c40\u7ed3\u675f",
                30, LobbyInk, TextAnchor.MiddleLeft, s, origin);
            TeamSettlementLabel(new Rect(36, 72, 600, 24), "ENTER THE GUNGEON  /  MULTIPLAYER",
                12, LobbyMuted, TextAnchor.MiddleLeft, s, origin);
            TeamSettlementLabel(new Rect(680, 34, 564, 30), view.detailLine,
                16, LobbyMuted, TextAnchor.MiddleRight, s, origin);
            int count = 0;
            for (int i = 0; i < view.rows.Count; i++)
                if (TeamSettlementParticipant(view.rows[i])) count++;
            count = Mathf.Max(1, count);
            float column = (1208f - (count - 1) * 24f) / count;
            int displayIndex = 0;
            for (int i = 0; i < view.rows.Count; i++)
            {
                SettlementViewRow row = view.rows[i];
                if (!TeamSettlementParticipant(row)) continue;
                float x = 36 + displayIndex++ * (column + 24);
                Texture2D plinth = LobbySprite("plinth_joined", false);
                GUI.color = before;
                if (plinth != null)
                    GUI.DrawTexture(new Rect(origin.x + (x + column / 2 - 60) * s,
                        origin.y + 188 * s, 120 * s, 60 * s), plinth, ScaleMode.ScaleToFit);
                DrawCardPortrait(row, new Rect(origin.x + (x + column / 2 - 48) * s,
                    origin.y + 120 * s, 96 * s, 96 * s));
                TeamSettlementLabel(new Rect(x, 254, column, 30), row.label, 19,
                    row.slot == mySlot ? LobbyGreen : LobbyInk, TextAnchor.MiddleCenter, s, origin);
                PlayerRunStats stats = RowStatsOf(row);
                string character = stats == null || stats.character == 255 ? "" : ShortNameOf((byte)stats.character);
                TeamSettlementLabel(new Rect(x, 288, column, 24), character + "  /  " + row.badge,
                    13, LobbyMuted, TextAnchor.MiddleCenter, s, origin);
                for (int n = 0; n < row.statLabels.Count && n < 6; n++)
                {
                    float y = 332 + n * 44;
                    TeamSettlementLabel(new Rect(x + 8, y, column * 0.56f, 30), row.statLabels[n],
                        15, LobbyMuted, TextAnchor.MiddleLeft, s, origin);
                    TeamSettlementLabel(new Rect(x + column * 0.56f, y, column * 0.44f - 8, 30), row.statValues[n],
                        17, LobbyInk, TextAnchor.MiddleRight, s, origin);
                    GUI.color = new Color32(49, 65, 57, 255);
                    GUI.DrawTexture(new Rect(origin.x + (x + 8) * s, origin.y + (y + 36) * s,
                        (column - 16) * s, Mathf.Max(1, s)), Texture2D.whiteTexture);
                    GUI.color = before;
                }
                settlementCardsDrawn++;
            }
            string status = !settlementFinalized ? "\u6b63\u5728\u540c\u6b65\u672c\u5c40\u6570\u636e"
                : IsClient ? "\u7b49\u5f85\u623f\u4e3b\u8fd4\u56de\u96c6\u7ed3\u524d\u5385" : "\u961f\u4f0d\u4fdd\u6301\u8fde\u63a5";
            TeamSettlementLabel(new Rect(36, 654, 800, 36), status, 15,
                LobbyMuted, TextAnchor.MiddleLeft, s, origin);
            if (!IsClient)
            {
                if (teamSettlementButton == null)
                {
                    teamSettlementButton = new GUIStyle(GUI.skin.button);
                    teamSettlementButton.normal.background = Texture2D.whiteTexture;
                    teamSettlementButton.hover.background = Texture2D.whiteTexture;
                    teamSettlementButton.active.background = Texture2D.whiteTexture;
                    teamSettlementButton.normal.textColor = teamSettlementButton.hover.textColor =
                        teamSettlementButton.active.textColor = LobbyInk;
                }
                teamSettlementButton.fontSize = Mathf.Max(10, Mathf.RoundToInt(17 * s));
                bool enabled = GUI.enabled;
                Color background = GUI.backgroundColor;
                GUI.enabled = settlementFinalized;
                GUI.backgroundColor = new Color32(54, 85, 68, 255);
                bool restart = GUI.Button(new Rect(origin.x + 1004 * s, origin.y + 648 * s, 240 * s, 48 * s),
                    "\u8fd4\u56de\u96c6\u7ed3\u524d\u5385", teamSettlementButton);
                GUI.enabled = enabled;
                GUI.backgroundColor = background;
                if (restart) RestartToFoyer();
            }
            GUI.color = before;
            settlementCardReport = "cards=" + displayIndex + " style=team-lobby size=" + Screen.width + "x" + Screen.height;
        }
    }
}
