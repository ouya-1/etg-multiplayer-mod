using System;

namespace EtgMultiplayer
{
    internal sealed class CoinBaselineSnapshotStateCore
    {
        private ulong coinBaselineSequence;
        private PendingCoinSnapshot pendingCoinSnapshot;

        // A completed receiver ignores replays. Keep the verified bytes until the wallet exists.
        private sealed class PendingCoinSnapshot
        {
            internal CoinBaselineWire.Receiver receiver;
            internal Guid wire, branch;
            internal uint epoch, binding;
            internal int floor;
            internal ulong sequence;
            internal bool[] seenChunks;
            internal float retryAt;
            internal byte[] payload;
        }

        internal bool AtSequenceLimit { get { return coinBaselineSequence == ulong.MaxValue; } }
        internal ulong PreparedSequence { get { return coinBaselineSequence + 1UL; } }
        internal ulong CommitNextSequence() { return ++coinBaselineSequence; }
        internal void ResetSequence() { coinBaselineSequence = 0UL; }

        internal bool HasPending { get { return pendingCoinSnapshot != null; } }
        internal bool HasPayload { get { return pendingCoinSnapshot.payload != null; } }
        internal bool RetryDue(float now) { return now >= pendingCoinSnapshot.retryAt; }

        private bool IsCurrent(EtgMultiplayerPlugin scope)
        {
            PendingCoinSnapshot pending = pendingCoinSnapshot;
            return pending != null && scope.MatchesCoinBaselineSnapshot(pending.receiver, pending.wire,
                pending.epoch, pending.binding, pending.floor, pending.branch);
        }

        internal void ExpireStale(EtgMultiplayerPlugin scope)
        {
            if (!IsCurrent(scope)) ReleasePending();
        }

        internal bool IsCurrentSequence(EtgMultiplayerPlugin scope, ulong sequence)
        {
            return IsCurrent(scope) && pendingCoinSnapshot.sequence == sequence;
        }

        internal void Begin(CoinBaselineWire.Receiver receiver, Guid wire, uint epoch, int floor,
            uint binding, Guid branch, ulong sequence)
        {
            pendingCoinSnapshot = new PendingCoinSnapshot {
                receiver = receiver, wire = wire, epoch = epoch, floor = floor, binding = binding,
                branch = branch, sequence = sequence
            };
        }

        internal bool MarkNewChunk(byte[] packet)
        {
            if (pendingCoinSnapshot.seenChunks == null)
                pendingCoinSnapshot.seenChunks = new bool[(BitConverter.ToInt32(packet, 16)
                    + CoinBaselineWire.Chunk - 1) / CoinBaselineWire.Chunk];
            int index = BitConverter.ToInt32(packet, 20) / CoinBaselineWire.Chunk;
            if (pendingCoinSnapshot.seenChunks[index]) return false;
            pendingCoinSnapshot.seenChunks[index] = true;
            return true;
        }

        internal void DeferPendingRetry(float nextRetry) { pendingCoinSnapshot.retryAt = nextRetry; }
        internal void CompletePending(byte[] payload) { pendingCoinSnapshot.payload = payload; }
        internal void ReleasePending() { pendingCoinSnapshot = null; }

        internal void ApplyPending(EtgMultiplayerPlugin scope)
        {
            byte[] payload = pendingCoinSnapshot.payload;
            ReleasePending();
            scope.ApplyPendingCoinSnapshot(payload);
        }
    }
}
