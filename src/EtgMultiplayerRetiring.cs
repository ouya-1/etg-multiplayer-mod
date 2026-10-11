using System.Collections.Generic;

namespace EtgMultiplayer
{
    // R5 (plan 8.5.3/8.5.4/8.6, cases R5-E01/E02): a terminal removes the entity's
    // gameplay immediately, but the *visual* may still need to play its death
    // presentation.  That presentation is a retiring visual with a namespace and an
    // instance token, and every exit path has to release it exactly once:
    // clip done, missing visual entry, timeout, floor/epoch change, disconnect.
    //
    // The accounting is a pure state machine so the offline suite can drive it
    // through all exits, including the hostile ones (dispose twice, dispose an
    // unknown token, reclaim while entries are active) which the old
    // fire-and-forget coroutine could not even express - it kept no record, so a
    // stale coroutine of a previous entity could destroy a live object that
    // happened to be handed the same id after a floor change (the exact
    // "same id, new namespace" hazard of R5-E02).
    public enum RetiringVisualReason
    {
        ClipDone = 0,
        Timeout = 1,
        MissingEntry = 2,
        TokenMismatch = 3,
        Reset = 4,
        Disconnect = 5,
    }

    public sealed class RetiringVisualLedger
    {
        // A token identifies one specific native object (its instance id), never just
        // the wire id: the wire id is namespace-local and may be handed out again
        // after a floor change.  Several presentations can be in flight at once
        // (a room can lose several enemies in one frame), so the state is per token.
        public int Active { get { return startedAt.Count; } }
        public long Begun { get { return begun; } }
        public long Disposed { get { return disposed; } }
        public long Reclaimed { get { return reclaimed; } }
        public long Mismatches { get { return mismatches; } }
        public float LastLatencyMs { get { return lastLatencyMs; } }
        public float MaxLatencyMs { get { return maxLatencyMs; } }

        private readonly Dictionary<int, float> startedAt = new Dictionary<int, float>();
        private long begun, disposed, reclaimed, mismatches;
        private readonly long[] byReason = new long[6];
        private float lastLatencyMs, maxLatencyMs;

        public long Count(RetiringVisualReason reason)
        {
            int index = (int)reason;
            return index >= 0 && index < byReason.Length ? byReason[index] : 0L;
        }

        // A token of 0 means "there is no body to own"; a token already in flight
        // cannot start a second presentation (a duplicate terminal must not leak a
        // second body for the same entity).
        public bool Begin(int token, float now)
        {
            if (token == 0 || startedAt.ContainsKey(token)) return false;
            startedAt[token] = now;
            begun++;
            return true;
        }

        // Every exit path funnels here.  Disposing an unknown or already-disposed
        // token is not an error: it is recorded as a mismatch and can never drive
        // the gauge negative (the old code had no such defence).
        public RetiringVisualReason Dispose(int token, RetiringVisualReason reason, float now)
        {
            float started;
            if (!startedAt.TryGetValue(token, out started))
            {
                mismatches++;
                return RetiringVisualReason.TokenMismatch;
            }
            startedAt.Remove(token);
            disposed++;
            int index = (int)reason;
            if (index >= 0 && index < byReason.Length) byReason[index]++;
            RecordLatency(now - started);
            return reason;
        }

        // Floor/epoch change and disconnect: whatever is still active is released
        // here, with the reason recorded, and the gauge can never stay stuck above
        // zero because a coroutine died with the scene.
        public int ReclaimAll(RetiringVisualReason reason, float now)
        {
            if (startedAt.Count == 0) return 0;
            int count = startedAt.Count;
            float oldest = float.MaxValue;
            foreach (KeyValuePair<int, float> entry in startedAt)
                if (entry.Value < oldest) oldest = entry.Value;
            startedAt.Clear();
            reclaimed += count;
            disposed += count;
            int index = (int)reason;
            if (index >= 0 && index < byReason.Length) byReason[index] += count;
            RecordLatency(now - oldest);
            return count;
        }

        private void RecordLatency(float elapsedSeconds)
        {
            float elapsed = elapsedSeconds * 1000f;
            if (elapsed < 0f) elapsed = 0f;
            lastLatencyMs = elapsed;
            if (elapsed > maxLatencyMs) maxLatencyMs = elapsed;
        }
    }
}
