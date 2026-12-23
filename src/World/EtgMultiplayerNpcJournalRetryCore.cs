namespace EtgMultiplayer
{
    internal sealed class EtgMultiplayerNpcJournalRetryCore
    {
        private bool npcHostJournalDirty;
        private float npcHostJournalRetry;

        internal bool IsDirty { get { return npcHostJournalDirty; } }
        internal float RetryRemaining { get { return npcHostJournalRetry; } }

        internal void MarkDirty()
        {
            npcHostJournalDirty = true;
        }

        internal void MarkSaved()
        {
            // A save pauses the retry clock; only a reset discards it.
            npcHostJournalDirty = false;
        }

        internal bool TryScheduleRetry(float dt)
        {
            if (!npcHostJournalDirty) return false;
            npcHostJournalRetry -= dt;
            if (npcHostJournalRetry > 0f) return false;
            npcHostJournalRetry = 0.5f;
            return true;
        }

        internal void Reset()
        {
            npcHostJournalDirty = false;
            npcHostJournalRetry = 0f;
        }
    }
}
