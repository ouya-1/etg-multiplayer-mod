namespace EtgMultiplayer
{
    internal static class ClientRecoveryGateCore
    {
        internal sealed class State<TJournal, THandshake>
            where TJournal : class
            where THandshake : class
        {
            private bool required;
            private TJournal journal;
            private THandshake handshake;

            internal bool Required { get { return required; } }
            internal TJournal Journal { get { return journal; } }
            internal THandshake Handshake { get { return handshake; } }

            internal void StageJournal(TJournal value) { journal = value; }
            internal void DiscardJournal() { journal = null; }
            internal void RequireJournalRecovery() { required = true; }
            internal void ClearRequirement() { required = false; }
            internal void YieldToHostResume() { required = false; journal = null; }

            // Transport invalidation is independent of the journal and local recovery gate.
            internal void InvalidateHandshake() { handshake = null; }
            internal void BindValidatedHandshake(THandshake value) { handshake = value; }

            internal bool TryConsumePublishedHandshake(THandshake expected)
            {
                if (expected == null || !object.ReferenceEquals(handshake, expected)) return false;
                journal = null;
                handshake = null;
                return true;
            }
        }
    }
}
