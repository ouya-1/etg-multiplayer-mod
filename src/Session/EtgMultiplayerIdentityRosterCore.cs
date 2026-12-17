namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class IdentityRosterCore
        {
            private byte identityRosterMask;
            private object identityRosterLease;

            internal void Reset()
            {
                identityRosterMask = 0;
                identityRosterLease = null;
            }

            internal bool Contains(int slot)
            {
                return (identityRosterMask & (1 << slot)) != 0;
            }

            internal bool MatchesMask(byte mask)
            {
                return identityRosterMask == mask;
            }

            // A nested ApplyRoster supersedes the outer loop even on an exact replay.
            internal object BeginLease()
            {
                object lease = new object();
                identityRosterLease = lease;
                return lease;
            }

            internal void SetMask(byte mask)
            {
                identityRosterMask = mask;
            }

            internal bool IsCurrent(object lease)
            {
                return object.ReferenceEquals(identityRosterLease, lease);
            }
        }
    }
}
