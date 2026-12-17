namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NetworkMenuJoinViewCore
        {
            private bool connectionFromBrowser;
            private bool steamJoining;
            private string steamJoinLobbyTarget = "";
            private MainMenuFoyerController networkMainMenu;
            private dfButton networkSteamCopyButton;

            internal bool FromBrowser { get { return connectionFromBrowser; } }
            internal bool Joining { get { return steamJoining; } }
            internal MainMenuFoyerController MainMenu { get { return networkMainMenu; } }
            internal dfButton CopyButton { get { return networkSteamCopyButton; } }

            internal void ClearBrowserOrigin() { connectionFromBrowser = false; }
            internal void MarkDirectoryOrigin() { connectionFromBrowser = true; }

            internal void SteamJoinAccepted(string target)
            {
                steamJoining = true;
                steamJoinLobbyTarget = target;
            }

            // A direct connection ends Steam progress without rewriting the last target.
            internal void DirectJoinAccepted() { steamJoining = false; }

            internal void ClearSteamJoin()
            {
                steamJoining = false;
                steamJoinLobbyTarget = "";
            }

            internal void BindMainMenu(MainMenuFoyerController menu) { networkMainMenu = menu; }
            internal void ReleaseMainMenu() { networkMainMenu = null; }
            internal void InstallCopyButton(dfButton button) { networkSteamCopyButton = button; }
            internal void ReleaseCopyButton() { networkSteamCopyButton = null; }
        }
    }
}
