using System;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Admission totals belong to the plugin's lifetime, not the current wire.
        private sealed class WireSessionAdmissionIdentityCore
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

            internal bool TryAcceptClient(EtgMultiplayerPlugin owner, Guid candidate)
            {
                if (candidate == Guid.Empty || candidate.Equals(wireSessionId)) return false;
                if (wireSessionId != Guid.Empty) owner.ClearGoopState();
                owner.ResetGoopWireSession();
                wireSessionId = candidate;
                return true;
            }

            internal void Leave() { wireSessionId = Guid.Empty; }
            internal void RejectContentManifest() { contentManifestRejections++; }
            internal void RejectProtocolMismatch() { protocolMismatchRejects++; }
        }
    }
}
