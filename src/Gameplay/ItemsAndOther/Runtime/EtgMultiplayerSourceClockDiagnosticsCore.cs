namespace EtgMultiplayer
{
    internal sealed class EtgMultiplayerSourceClockDiagnosticsCore
    {
        private readonly SourceClockTraceRow[] sourceClockTraceRows;
        private int sourceClockTraceHead, sourceClockTraceCount;
        private float sourceClockDiagAt;
        private long sourceClockExtrapFrames, sourceClockHoldFrames, sourceClockRecoverFrames;

        internal EtgMultiplayerSourceClockDiagnosticsCore(int capacity)
        {
            sourceClockTraceRows = new SourceClockTraceRow[capacity];
        }

        internal long ExtrapFrames { get { return sourceClockExtrapFrames; } }
        internal long HoldFrames { get { return sourceClockHoldFrames; } }
        internal long RecoverFrames { get { return sourceClockRecoverFrames; } }

        internal void Record(SourceClockTraceRow row)
        {
            sourceClockTraceRows[sourceClockTraceHead] = row;
            sourceClockTraceHead++;
            if (sourceClockTraceHead >= sourceClockTraceRows.Length) sourceClockTraceHead = 0;
            if (sourceClockTraceCount < sourceClockTraceRows.Length) sourceClockTraceCount++;
        }

        internal void CountMode(byte mode)
        {
            if (mode == SourceSampleClock.ModeExtrap) sourceClockExtrapFrames++;
            else if (mode == SourceSampleClock.ModeHold) sourceClockHoldFrames++;
            else if (mode == SourceSampleClock.ModeRecover) sourceClockRecoverFrames++;
        }

        internal bool TryBeginLog(float now)
        {
            if (now - sourceClockDiagAt < 5f) return false;
            sourceClockDiagAt = now;
            return true;
        }

        internal void Reset()
        {
            // Only the cursor and count define the live range. Reuse the backing array.
            sourceClockExtrapFrames = sourceClockHoldFrames = sourceClockRecoverFrames = 0;
            sourceClockTraceHead = sourceClockTraceCount = 0;
            sourceClockDiagAt = 0f;
        }
    }
}
