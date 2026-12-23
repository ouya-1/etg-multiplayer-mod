namespace EtgMultiplayer
{
    internal sealed class RosterAnnouncementLedgerCore
    {
        private bool hasRosterRevision;
        private uint rosterRevision = 1;
        private float peerAnnounceTimer;
        // Counts new participants denied a held seat across peer-state resets.
        private long sessionFullRejections;

        internal bool HasReceivedRoster { get { return hasRosterRevision; } }
        internal uint Revision { get { return rosterRevision; } }
        internal long FullRejections { get { return sessionFullRejections; } }

        internal void AcceptRoster() { hasRosterRevision = true; }
        internal void InvalidateReceivedRoster() { hasRosterRevision = false; }
        internal void AdvanceMembershipRevision() { rosterRevision++; }
        internal void RecordFullRejection() { sessionFullRejections++; }
        internal void AnnounceOnNextTick() { peerAnnounceTimer = 0f; }

        internal bool TryBeginAnnouncement(float dt, bool canBroadcast)
        {
            peerAnnounceTimer -= dt;
            if (!canBroadcast || peerAnnounceTimer > 0f) return false;
            peerAnnounceTimer = 0.5f;
            return true;
        }
    }
}
