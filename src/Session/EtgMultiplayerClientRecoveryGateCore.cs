namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class ClientRecoveryGateCore
        {
            private bool required;
            private ClientRecoveryJournal journal;
            private ClientRecoveryHandshake handshake;

            internal bool Required { get { return required; } }
            internal ClientRecoveryJournal Journal { get { return journal; } }
            internal ClientRecoveryHandshake Handshake { get { return handshake; } }

            internal void StageJournal(ClientRecoveryJournal value) { journal = value; }
            internal void DiscardJournal() { journal = null; }
            internal void RequireJournalRecovery() { required = true; }
            internal void ClearRequirement() { required = false; }
            internal void YieldToHostResume() { required = false; journal = null; }

            // Transport invalidation is independent of the journal and local recovery gate.
            internal void InvalidateHandshake() { handshake = null; }
            internal void BindValidatedHandshake(ClientRecoveryHandshake value) { handshake = value; }

            internal bool TryConsumePublishedHandshake(ClientRecoveryHandshake expected)
            {
                if (expected == null || !object.ReferenceEquals(handshake, expected)) return false;
                journal = null;
                handshake = null;
                return true;
            }
        }

        private readonly ClientRecoveryGateCore clientRecoveryGate = new ClientRecoveryGateCore();
        private bool clientRecoveryRequired { get { return clientRecoveryGate.Required; } }
        private ClientRecoveryJournal pendingClientJournal { get { return clientRecoveryGate.Journal; } }
        private ClientRecoveryHandshake clientRecoveryHandshake { get { return clientRecoveryGate.Handshake; } }
    }
}
