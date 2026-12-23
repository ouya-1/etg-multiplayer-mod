namespace EtgMultiplayer
{
    internal sealed class CoinAnnounceCursorCore
    {
        private int coinAnnounceRetryCursor;
        private float coinAnnounceLastWakeAt = -10f;
        private int hostRecentTeamMintCursor;

        internal bool IsWakeThrottled(float now, float throttleSeconds)
        {
            return now - coinAnnounceLastWakeAt < throttleSeconds;
        }

        internal void RecordHeadWake(float now) { coinAnnounceLastWakeAt = now; }

        internal int RetryStart(int keyCount) { return coinAnnounceRetryCursor % keyCount; }

        // Advance one slot after the pass, even when no retry was due.
        internal void CompleteRetryPass(int start, int keyCount)
        {
            coinAnnounceRetryCursor = (start + 1) % keyCount;
        }

        // Clearing client announces and clearing the host ring have distinct lifetimes.
        internal void ResetAnnounces()
        {
            coinAnnounceRetryCursor = 0;
            coinAnnounceLastWakeAt = -10f;
        }

        internal int TeamMintIndex { get { return hostRecentTeamMintCursor; } }

        internal void AdvanceTeamMint()
        {
            hostRecentTeamMintCursor = (hostRecentTeamMintCursor + 1) % EtgMultiplayerPlugin.HostRecentTeamMintCapacity;
        }

        internal void ResetTeamMints() { hostRecentTeamMintCursor = 0; }
    }
}
