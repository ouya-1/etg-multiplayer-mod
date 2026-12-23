namespace EtgMultiplayer
{
    internal sealed class ActiveItemResendTraceCore
    {
        private int activeItemResendCursor;
        private string activeItemUseLastReplay = "none";
        private string activeItemUseLastUnknown = "none";
        private string activeItemUseLastReject = "none";

        internal int Cursor { get { return activeItemResendCursor; } }
        internal string LastReplay { get { return activeItemUseLastReplay; } }
        internal string LastUnknown { get { return activeItemUseLastUnknown; } }
        internal string LastReject { get { return activeItemUseLastReject; } }

        // The sweep rebuilds its scratch list each tick. A partial delivery must revisit
        // the same answer, so choosing an index never advances past it.
        internal int ResendIndex(int count)
        {
            if (activeItemResendCursor >= count) activeItemResendCursor = 0;
            return activeItemResendCursor;
        }

        internal void AdvancePastAnswer() { activeItemResendCursor++; }
        internal void ResetCursor() { activeItemResendCursor = 0; }

        internal void RecordReplay(uint ordinal, int slot, byte result, byte reason, int itemId, byte profile)
        {
            activeItemUseLastReplay = "ordinal=" + ordinal + " slot=" + slot
                + " result=" + result + " reason=" + reason + " item=" + itemId + " profile=" + profile;
        }

        internal void RecordIndeterminateReplay(uint ordinal, int slot)
        {
            activeItemUseLastReplay = "indeterminate ordinal=" + ordinal + " slot=" + slot;
        }

        internal void RecordConflict(uint ordinal, int slot)
        {
            activeItemUseLastReplay = "conflict ordinal=" + ordinal + " slot=" + slot;
        }

        internal void RecordUnprovenReplay(uint ordinal, int slot)
        {
            activeItemUseLastReplay = "unproven ordinal=" + ordinal + " slot=" + slot;
        }

        internal void RecordDeferredFull(uint ordinal, int slot)
        {
            activeItemUseLastReplay = "deferred-full ordinal=" + ordinal + " slot=" + slot;
        }

        internal void RecordUnknown(byte profile, int itemId, uint ordinal, int slot, string detail)
        {
            activeItemUseLastUnknown = "profile=" + profile + " item=" + itemId + " ordinal=" + ordinal
                + " slot=" + slot + " " + detail;
        }

        internal void RecordReject(byte profile, int itemId, uint ordinal, byte reason, string detail)
        {
            activeItemUseLastReject = "profile=" + profile + " item=" + itemId + " ordinal=" + ordinal
                + " reason=" + reason + " [" + detail + "]";
        }

        internal void ClearReplayAndUnknown()
        {
            activeItemUseLastReplay = "none";
            activeItemUseLastUnknown = "none";
        }

        internal void ClearReject() { activeItemUseLastReject = "none"; }
    }
}
