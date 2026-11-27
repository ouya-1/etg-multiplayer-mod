// Compiled in memory alongside each version's complete DrawTeamVitals and its text dependencies.
namespace UnityEngine
{
    public static class GUI
    {
        public static GUISkin skin = new GUISkin();
        public static Color color = Color.white;
        public static readonly GUIStyle[] Styles = new GUIStyle[12];
        public static readonly string[] Text = new string[12];
        public static int Count;
        public static void Label(Rect rect, string text, GUIStyle style) { Styles[Count] = style; Text[Count++] = text; }
        public static void DrawTexture(Rect rect, Texture2D texture) { }
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int MaxPeers = 3;
        private sealed class PlayerVitals { public float health, maximum, armor = 0f; }
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private readonly Dictionary<int, object> remotePlayers = new Dictionary<int, object>();
        private readonly bool[] down = new bool[4];
        private bool sessionStarted = true, settlementVisible = false, gameOverRequested = false, IsClient = false;
        private byte mySlot = 0;
        private bool IsCoopDown(int slot) { return down[slot]; }
        private Vector2 HudOrigin() { return Vector2.zero; }
        private bool NativeHealthBottom(out float bottom) { bottom = 0; return false; }
        private float DisplayedPingMs(int slot) { return -1f; }
        private void LogPingRows() { }

        private void Draw() { GUI.Count = 0; DrawTeamVitals(); }

        // Ordered pairs of actual name/value calls, excluding the latency style. Null pairs are missing rows.
        private void Expect(string scenario, string[] rows)
        {
            Draw();
            int i = 0;
            for (int row = 0; row < rows.Length; row++)
            {
                if (rows[row] == null) continue;
                while (i < GUI.Count && GUI.Styles[i] == teamLatencyStyle) i++;
                if (i == GUI.Count || GUI.Styles[i] != (row % 2 == 0 ? teamNameStyle : teamValueStyle) || GUI.Text[i] != rows[row])
                    throw new Exception(scenario + ": expected '" + rows[row] + "', got '" + (i < GUI.Count ? GUI.Text[i] : "<no call>") + "'");
                i++;
            }
            if (i != GUI.Count) throw new Exception(scenario + ": unexpected extra GUI.Label");
        }

        private long Measure(bool changing)
        {
            long start = 0;
            for (int i = -128; i < 2048; i++) // warm the same inputs, including the changing case
            {
                if (i == 0) start = GC.GetAllocatedBytesForCurrentThread();
                if (changing)
                {
                    playerNames[2] = (i & 1) == 0 ? "Delta" : "Echo";
                    playerVitals[2].health = (i & 1) + 1;
                }
                Draw();
            }
            return GC.GetAllocatedBytesForCurrentThread() - start;
        }

        public static long[] Run() { return new EtgMultiplayerPlugin().Cases(); }
        private long[] Cases()
        {
            localPlayerName = "Host";
            playerNames[0] = "Roster"; // own name wins over the table, even after changing seats
            playerNames[2] = "ABCDEFGH\U0001F600long";
            playerNames[3] = "ABCDEFGHIJKL";
            playerVitals[0] = new PlayerVitals { health = 3, maximum = 6 };
            playerVitals[1] = new PlayerVitals { health = 0.5f, maximum = 4 };
            playerVitals[2] = new PlayerVitals { health = 2.5f, maximum = 5 };
            playerVitals[3] = new PlayerVitals();
            for (int slot = 1; slot <= MaxPeers; slot++) remotePlayers[slot] = this;
            string[] rows = { "P1 Host", "3/6", "P2", "0.5/4", "P3 ABCDEFGH…", "2.5/5", "P4 ABCDEFGHI…", "0/0" };
            Expect("four seats, missing name, nine-unit cap, intact surrogate", rows);
            long stable = Measure(false);
            Expect("warmed four seats", rows);
            long changing = Measure(true);
            rows[4] = "P3 Echo"; rows[5] = "2/5";
            Expect("alternating remote rename and health", rows);

            playerNames[3] = "P4"; rows[6] = "P4";
            playerNames[1] = "Scout"; rows[2] = "P2 Scout";
            Expect("literal slot name without duplicate prefix; former placeholder renamed", rows);
            IsClient = true; mySlot = 1; remotePlayers[0] = this; remotePlayers.Remove(1);
            rows[0] = "P1 Roster"; rows[2] = "P2 Host";
            Expect("local name follows seat, old seat uses roster", rows);

            remotePlayers.Remove(2); rows[5] = "--"; Expect("disconnect", rows);
            down[2] = true; rows[5] = "倒地"; Expect("down takes precedence over disconnected", rows);
            remotePlayers[2] = this; Expect("reconnect while down", rows);
            playerVitals[2].health = 1.5f; down[2] = false; rows[5] = "1.5/5"; Expect("revive with current health", rows);
            playerVitals[2].maximum = 7.5f; rows[5] = "1.5/7.5"; Expect("maximum only", rows);
            playerVitals[2].health = 0f; rows[5] = "0/7.5"; Expect("health only", rows);

            playerVitals.Remove(2); rows[4] = rows[5] = null; Expect("no vitals, no label call", rows);
            GameManager.Instance.IsPaused = true; Expect("HUD suppressed, no label calls", new string[0]);
            GameManager.Instance.IsPaused = false;
            playerNames[2] = "Return"; playerVitals[2] = new PlayerVitals { health = 4, maximum = 8 };
            rows[4] = "P3 Return"; rows[5] = "4/8"; Expect("row restored with new text", rows);
            return new long[] { stable, changing };
        }
    }
}
