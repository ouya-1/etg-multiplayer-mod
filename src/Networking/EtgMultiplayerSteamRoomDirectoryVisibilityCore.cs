namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class SteamRoomDirectoryVisibilityCore
        {
            private bool directoryVisible;
            private SteamRoomVisibility steamRoomVisibility;
            private float steamMembershipRefreshAt = -1f;

            internal bool DirectoryVisible { get { return directoryVisible; } }
            internal SteamRoomVisibility RoomVisibility { get { return steamRoomVisibility; } }

            internal void ShowDirectory() { directoryVisible = true; }
            internal void HideDirectory() { directoryVisible = false; }
            internal void SelectRoomVisibility(SteamRoomVisibility choice) { steamRoomVisibility = choice; }

            internal bool TryBeginMembershipRefresh(bool scopeChanged, float now)
            {
                if (scopeChanged || now >= steamMembershipRefreshAt)
                {
                    steamMembershipRefreshAt = now + SteamMembershipRefreshSeconds;
                    return true;
                }
                return false;
            }

            internal void InvalidateMembership() { steamMembershipRefreshAt = -1f; }
        }
    }
}
