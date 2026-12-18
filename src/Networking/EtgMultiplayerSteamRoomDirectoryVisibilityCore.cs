namespace EtgMultiplayer
{
    internal sealed class SteamRoomDirectoryVisibilityCore
    {
        private bool directoryVisible;
        private SteamRoomVisibility steamRoomVisibility;
        private float steamMembershipRefreshAt = -1f;

        internal bool DirectoryVisible { get { return directoryVisible; } }
        internal SteamRoomVisibility RoomVisibility { get { return steamRoomVisibility; } }

        internal void ShowDirectory() { directoryVisible = true; }
        internal void HideDirectory() { directoryVisible = false; }
        internal void SelectRoomVisibility(SteamRoomVisibility choice) { steamRoomVisibility = choice; }

        internal bool TryBeginMembershipRefresh(bool scopeChanged, float now, float refreshSeconds)
        {
            if (scopeChanged || now >= steamMembershipRefreshAt)
            {
                steamMembershipRefreshAt = now + refreshSeconds;
                return true;
            }
            return false;
        }

        internal void InvalidateMembership() { steamMembershipRefreshAt = -1f; }
    }
}
