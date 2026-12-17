namespace EtgMultiplayer
{
    internal sealed class FoyerLobbyMembershipCore
    {
        private uint lobbyEpoch, lobbyRevision;
        private byte lobbyMembers, lastPublishedLobbyHoldMask;
        private float lobbyHostLostAt = -1f;
        private float lobbyNameAt;

        internal uint Epoch { get { return lobbyEpoch; } }
        internal uint Revision { get { return lobbyRevision; } }
        internal byte Members { get { return lobbyMembers; } }
        internal byte PublishedHolds { get { return lastPublishedLobbyHoldMask; } }
        internal float HostLostAt { get { return lobbyHostLostAt; } }
        internal float NextNameAt { get { return lobbyNameAt; } }

        internal void BeginHostEpoch(uint seed, uint retiredEpoch)
        {
            lobbyEpoch = seed;
            if (lobbyEpoch == 0 || lobbyEpoch == retiredEpoch) lobbyEpoch++;
            if (lobbyEpoch == 0) lobbyEpoch = 1;
            lobbyRevision = 1;
        }

        // The client tracks the received revision separately from the host counter.
        internal void AcceptHostEpoch(uint epoch) { lobbyEpoch = epoch; }
        internal void AdvanceRevision() { lobbyRevision++; }
        internal void ReconcileMembers(byte members) { lobbyMembers = members; }
        internal void ReleaseExpiredSeat(int slot) { lobbyMembers &= (byte)~(1 << slot); }
        internal void PublishHeldSeats(byte holds) { lastPublishedLobbyHoldMask = holds; }

        // Keep these at their individual ResetFoyerLobby boundaries. Name cadence survives.
        internal void ClearVersion() { lobbyEpoch = lobbyRevision = 0; }
        internal void ClearMembers() { lobbyMembers = 0; }
        internal void ClearPublishedHolds() { lastPublishedLobbyHoldMask = 0; }
        internal void ClearHostLoss() { lobbyHostLostAt = -1f; }

        internal void BeginHostLoss(float now) { lobbyHostLostAt = now; }
        internal void TeamNameSent(float now) { lobbyNameAt = now + 1f; }
        internal void FoyerNameSent(float now) { lobbyNameAt = now + 2f; }
    }
}
