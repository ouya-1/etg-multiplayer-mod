using System;

namespace EtgMultiplayer
{
    internal static class WireSessionAdmissionIdentityCore
    {
        internal static bool CanAcceptClient(Guid current, Guid candidate)
        {
            return candidate != Guid.Empty && !candidate.Equals(current);
        }

        // Admission totals belong to the plugin's lifetime, not the current wire.
        internal sealed class State
        {
            private Guid wireSessionId;
            private long contentManifestRejections;
            private long protocolMismatchRejects;

            internal Guid WireSessionId { get { return wireSessionId; } }
            internal long ContentManifestRejections { get { return contentManifestRejections; } }
            internal long ProtocolMismatchRejects { get { return protocolMismatchRejects; } }

            internal void BeginHost(Guid derived)
            {
                wireSessionId = derived;
                if (wireSessionId == Guid.Empty) wireSessionId = Guid.NewGuid();
            }

            internal void AcceptClient(Guid candidate) { wireSessionId = candidate; }

            internal void Leave() { wireSessionId = Guid.Empty; }
            internal void RejectContentManifest() { contentManifestRejections++; }
            internal void RejectProtocolMismatch() { protocolMismatchRejects++; }
        }
    }
}
