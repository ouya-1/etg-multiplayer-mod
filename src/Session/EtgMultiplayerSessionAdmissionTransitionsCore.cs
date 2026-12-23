using System;

namespace EtgMultiplayer
{
    internal sealed class SessionAdmissionTransitionsCore
    {
        private bool followingHostLoad;
        private Guid admissionAttemptId;
        private bool clientTeamEntryGranted;
        private long envelopeRejects;
        private bool reopenNetworkMenuAfterLeave;

        internal bool FollowingHostLoad { get { return followingHostLoad; } }
        internal Guid AdmissionAttemptId { get { return admissionAttemptId; } }
        internal bool ClientTeamEntryGranted { get { return clientTeamEntryGranted; } }
        internal long EnvelopeRejects { get { return envelopeRejects; } }
        internal bool ReopenNetworkMenuAfterLeave { get { return reopenNetworkMenuAfterLeave; } }

        internal void BeginAdmissionAttempt() { admissionAttemptId = Guid.NewGuid(); }
        internal void EndAdmissionAttempt() { admissionAttemptId = Guid.Empty; }

        internal void RevokeTeamEntry() { clientTeamEntryGranted = false; }
        internal void ObserveTeamEntryGrant(byte grant) { clientTeamEntryGranted |= grant == 1; }

        internal void BeginHostFloorLoad() { followingHostLoad = true; }
        internal void EndHostFloorLoad() { followingHostLoad = false; }

        internal void RecordEnvelopeReject() { envelopeRejects++; }

        internal void RequestMenuReopenAfterLeave() { reopenNetworkMenuAfterLeave = true; }
        internal void CompleteMenuReopen() { reopenNetworkMenuAfterLeave = false; }
    }
}
