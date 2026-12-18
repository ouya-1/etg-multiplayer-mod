using System;
using System.Collections.Generic;

public class dfControl
{
    public bool IsVisible = true, IsEnabled = true, CanFocus = true, IsInteractive = true;
    public int TabIndex;
    public UIKeyControls Keys = new UIKeyControls();
    public T GetComponent<T>() where T : class { return Keys as T; }
    public void Focus() { if (IsVisible && IsEnabled && CanFocus) dfGUIManager.ActiveControl = this; }
}
public class dfPanel : dfControl { }
public class UIKeyControls { public dfControl up, down, left, right; }
public static class dfGUIManager
{
    public static dfControl ActiveControl, Modal;
    public static dfControl GetModalControl() { return Modal; }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int rebuilds, checks;
        internal static void SetMenuNavigation(List<dfControl> controls)
        {
            rebuilds++;
            for (int i = 0; i < controls.Count; i++)
            {
                controls[i].Keys.up = controls[(i + controls.Count - 1) % controls.Count];
                controls[i].Keys.down = controls[(i + 1) % controls.Count];
                controls[i].TabIndex = i;
            }
        }
        private static void Check(bool condition, string label)
        {
            checks++;
            if (!condition) throw new Exception(label);
        }
        public static void Main()
        {
            LobbyNavigation nav = new LobbyNavigation();
            dfPanel panel = new dfPanel();
            dfControl first = new dfControl(), middle = new dfControl(), last = new dfControl();
            middle.IsEnabled = false;
            nav.Reset(new List<dfControl> { first, middle, last, first });
            nav.Refresh(panel);
            Check(first.Keys.down == last && last.Keys.down == first, "disabled excluded and no duplicates");
            Check(dfGUIManager.ActiveControl == null, "initial refresh does not take native input");
            int before = rebuilds;
            nav.Refresh(panel);
            Check(rebuilds == before, "stable chain is not rebuilt every frame");
            middle.IsEnabled = true;
            nav.Refresh(panel);
            Check(first.Keys.down == middle && middle.Keys.down == last, "newly enabled control is reachable");
            middle.Focus();
            nav.Refresh(panel);
            middle.IsVisible = false;
            dfGUIManager.ActiveControl = null;
            nav.Refresh(panel);
            Check(dfGUIManager.ActiveControl == first, "hidden focus repaired");
            Check(middle.Keys.down == null && middle.TabIndex == -1, "hidden link and tab stop cleared");
            last.Focus();
            nav.Refresh(panel);
            last.IsEnabled = false;
            nav.Refresh(panel);
            Check(dfGUIManager.ActiveControl == first, "disabled focus repaired");
            first.Focus();
            nav.Refresh(panel);
            middle.IsVisible = true;
            dfControl external = new dfControl();
            dfGUIManager.ActiveControl = external;
            first.IsEnabled = false;
            nav.Refresh(panel);
            Check(dfGUIManager.ActiveControl == external, "external focus is preserved");
            middle.Focus();
            nav.Refresh(panel);
            middle.IsInteractive = false;
            last.IsEnabled = true;
            dfGUIManager.Modal = new dfPanel();
            nav.Refresh(panel);
            Check(dfGUIManager.ActiveControl == middle, "another modal prevents focus theft");
            dfGUIManager.Modal = null;
            nav.Refresh(panel);
            Check(dfGUIManager.ActiveControl == last, "focus repaired after modal closes");
            nav.Reset(new List<dfControl> { first });
            Check(last.Keys.down == null, "view transition clears previous links");
            first.IsEnabled = true;
            nav.Refresh(panel);
            Check(first.Keys.down == first, "single enabled command loops to itself");
            first.CanFocus = false;
            nav.Refresh(panel);
            Check(first.Keys.down == null, "nonfocusable control is excluded");
            nav.Reset(new List<dfControl>());
            nav.Refresh(panel);
            Check(true, "empty page is safe");

            LobbyNavigation other = new LobbyNavigation();
            dfControl anchor = new dfControl(), action = new dfControl(), only = new dfControl();
            nav.BoardAnchor = anchor;
            nav.BoardActions = new List<dfControl> { action };
            nav.Reset(new List<dfControl> { anchor });
            nav.Refresh(panel);
            other.Reset(new List<dfControl> { only });
            other.Refresh(panel);
            Check(action.Keys.down == anchor && anchor.Keys.down == action && only.Keys.down == only,
                "network and foyer chains stay independent, including inserted board actions");
            other.Reset(new List<dfControl>());
            other.Refresh(panel);
            Check(only.TabIndex == -1 && anchor.Keys.down == action && action.TabIndex == 0,
                "resetting one navigation does not clear the other");
            Console.WriteLine("LOBBY_NAVIGATION PASS checks=" + checks);
        }
    }
}
