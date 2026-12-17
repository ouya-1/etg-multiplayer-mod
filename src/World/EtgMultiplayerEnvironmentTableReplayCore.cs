namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class EnvironmentTableReplayCore
        {
            private bool tablePushDirty;
            private float tablePushReportTimer;
            private float hostTablePushTimer;
            private int pendingEnvironmentCursor;
            private int pendingTableFlipCursor;

            internal bool TakeHostPushTick(float dt)
            {
                hostTablePushTimer -= dt;
                if (hostTablePushTimer > 0f) return false;
                hostTablePushTimer = TablePushReportInterval;
                return true;
            }

            internal bool TakeClientPushTick(float dt)
            {
                tablePushReportTimer -= dt;
                if (tablePushReportTimer > 0f) return false;
                tablePushReportTimer = TablePushReportInterval;
                return true;
            }

            internal void InvalidatePushSnapshot() { tablePushDirty = true; }
            internal bool NeedsPushSnapshot() { return tablePushDirty; }
            internal void CommitPushSnapshot() { tablePushDirty = false; }

            // Environment entries are copied afresh on every drain. Rotate across
            // these copies, wrapping only when the next index is out of range.
            internal int TakeEnvironmentIndex(int count)
            {
                if (pendingEnvironmentCursor >= count) pendingEnvironmentCursor = 0;
                return pendingEnvironmentCursor++;
            }

            // Flip entries, in contrast, keep the same snapshot until exhausted.
            internal bool FlipSnapshotExhausted(int count) { return pendingTableFlipCursor >= count; }
            internal void BeginFlipSnapshot() { pendingTableFlipCursor = 0; }
            internal int TakeFlipIndex() { return pendingTableFlipCursor++; }

            // Preserve the distinct reset points around world and scratch cleanup.
            internal void ResetPushClocks() { tablePushReportTimer = hostTablePushTimer = 0f; }
            internal void ResetReplayCursors() { pendingEnvironmentCursor = pendingTableFlipCursor = 0; }
            internal void FinishFloorClear() { tablePushDirty = false; }
        }
    }
}
