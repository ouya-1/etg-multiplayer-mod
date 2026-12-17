namespace EtgMultiplayer
{
    internal sealed class FoyerLobbyNavigationCore
    {
        private bool foyerLobbyCollapsed;
        private int foyerLanIndex;

        internal bool IsCollapsed { get { return foyerLobbyCollapsed; } }
        internal int LanIndex { get { return foyerLanIndex; } }

        internal void Collapse()
        {
            foyerLobbyCollapsed = true;
        }

        internal void Expand()
        {
            foyerLobbyCollapsed = false;
        }

        internal void ResetLanSelection()
        {
            foyerLanIndex = 0;
        }

        internal bool TryCycleLanAddress(int addressCount)
        {
            if (addressCount <= 1) return false;
            foyerLanIndex = (foyerLanIndex + 1) % addressCount;
            return true;
        }
    }
}
