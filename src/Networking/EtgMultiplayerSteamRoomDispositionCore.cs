namespace EtgMultiplayer
{
    internal sealed class SteamRoomDispositionCore
    {
        private string steamLastEnterDetail = "none";
        private string steamError = "";
        private long steamUnexpectedPeers;
        private bool pendingSteamRemovedReturnToMenu;

        internal string LastEnterDetail { get { return steamLastEnterDetail; } }
        internal string Error { get { return steamError; } }
        internal long UnexpectedPeers { get { return steamUnexpectedPeers; } }
        internal bool MenuReturnPending { get { return pendingSteamRemovedReturnToMenu; } }

        internal void RecordEnterResult(uint response, bool locked, bool ioFailure, int members)
        {
            steamLastEnterDetail = "response=" + response + " locked=" + (locked ? 1 : 0)
                + " io=" + (ioFailure ? 1 : 0) + " members=" + members;
        }

        internal void MarkMidRunEntry() { steamLastEnterDetail += " midrun=1"; }

        internal void RecordError(string message) { steamError = message; }
        internal void ClearError() { steamError = ""; }

        internal void NoteUnexpectedPeer() { steamUnexpectedPeers++; }

        internal void DeferMenuReturn() { pendingSteamRemovedReturnToMenu = true; }
        internal void ClearDeferredMenuReturn() { pendingSteamRemovedReturnToMenu = false; }
    }
}
