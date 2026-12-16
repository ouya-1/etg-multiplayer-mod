using System.Collections.Generic;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly LobbyNavigation networkLobbyNavigation = new LobbyNavigation();
        private readonly LobbyNavigation foyerLobbyNavigation = new LobbyNavigation();

        private sealed class LobbyNavigation
        {
            private List<dfControl> candidates = new List<dfControl>();
            private readonly List<dfControl> active = new List<dfControl>();
            private readonly List<dfControl> next = new List<dfControl>();
            private dfControl lastFocus;
            public dfControl BoardAnchor;
            public List<dfControl> BoardActions;

            public void Reset(List<dfControl> controls)
            {
                foreach (dfControl control in candidates) ClearLink(control);
                candidates = controls;
                int boardIndex = BoardAnchor == null ? -1 : controls.IndexOf(BoardAnchor);
                if (boardIndex >= 0) candidates.InsertRange(boardIndex, BoardActions);
                active.Clear();
                lastFocus = null;
            }

            private static void ClearLink(dfControl control)
            {
                if (control == null) return;
                UIKeyControls keys = control.GetComponent<UIKeyControls>();
                if (keys != null) keys.up = keys.down = keys.left = keys.right = null;
                control.TabIndex = -1;
            }

            public void Refresh(dfPanel panel)
            {
                if (panel == null || !panel.IsVisible) return;
                dfControl focus = dfGUIManager.ActiveControl;
                if (focus != null && candidates.Contains(focus)) lastFocus = focus;
                next.Clear();
                foreach (dfControl control in candidates)
                    if (control != null && control.IsVisible && control.IsEnabled
                        && control.CanFocus && control.IsInteractive && !next.Contains(control))
                        next.Add(control);
                bool changed = next.Count != active.Count;
                for (int i = 0; !changed && i < next.Count; i++) changed = next[i] != active[i];
                if (changed)
                {
                    foreach (dfControl control in candidates)
                        if (!next.Contains(control)) ClearLink(control);
                    active.Clear();
                    active.AddRange(next);
                    SetMenuNavigation(active);
                }
                // Repair a disabled/hidden focus, but never steal focus from a
                // textbox or a different modal. Initial native foyer input stays native.
                dfControl modal = dfGUIManager.GetModalControl();
                if (active.Count > 0 && lastFocus != null && !active.Contains(lastFocus)
                    && (focus == null || focus == lastFocus)
                    && (modal == null || modal == panel))
                {
                    active[0].Focus();
                    lastFocus = active[0];
                }
            }
        }
    }
}
