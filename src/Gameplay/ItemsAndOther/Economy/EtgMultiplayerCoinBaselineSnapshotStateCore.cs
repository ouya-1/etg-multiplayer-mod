using System;

namespace EtgMultiplayer
{
    internal sealed class CoinBaselineSnapshotStateCore
    {
        private ulong coinBaselineSequence;
        private PendingCoinSnapshot pendingCoinSnapshot;
        private PendingCoinSnapshot failedInstall;
        private bool retryRequested;
        private readonly HostCut[] lastCuts = new HostCut[4];

        private struct HostCut
        {
            internal Guid wire, incarnation;
            internal uint epoch, binding;
            internal CoinBaselineWire.Snapshot snapshot;
        }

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
        internal void ResetSequence()
        {
            coinBaselineSequence = 0UL;
            failedInstall = null;
            Array.Clear(lastCuts, 0, lastCuts.Length);
        }

        internal CoinBaselineWire.Snapshot ForRequest(int slot, Guid wire, uint epoch, Guid incarnation,
            uint binding, int floor, uint frontier, byte[] payload)
        {
            HostCut cut = lastCuts[slot];
            if (cut.snapshot != null && cut.wire == wire && cut.epoch == epoch && cut.incarnation == incarnation
                && cut.binding == binding && cut.snapshot.floor == floor && cut.snapshot.frontier == frontier
                && System.Linq.Enumerable.SequenceEqual(cut.snapshot.bytes, payload)) return cut.snapshot;
            CoinBaselineWire.Snapshot next = new CoinBaselineWire.Snapshot(payload, CommitNextSequence(), floor, frontier);
            lastCuts[slot] = new HostCut { wire = wire, epoch = epoch, incarnation = incarnation,
                binding = binding, snapshot = next };
            return next;
        }

        internal bool HasPending { get { return pendingCoinSnapshot != null; } }
        internal bool HasPayload { get { return pendingCoinSnapshot.payload != null; } }
        internal bool RetryDue(float now) { return now >= pendingCoinSnapshot.retryAt; }

        private static bool IsCurrent(EtgMultiplayerPlugin scope, PendingCoinSnapshot pending)
        {
            return pending != null && scope.MatchesCoinBaselineSnapshot(pending.receiver, pending.wire,
                pending.epoch, pending.binding, pending.floor, pending.branch);
        }

        internal bool ExpireStale(EtgMultiplayerPlugin scope)
        {
            if (!HasPending || IsCurrent(scope, pendingCoinSnapshot)) return false;
            ReleasePending();
            return true;
        }

        internal bool IsCurrentSequence(EtgMultiplayerPlugin scope, ulong sequence)
        {
            return IsCurrent(scope, pendingCoinSnapshot) && pendingCoinSnapshot.sequence == sequence;
        }

        internal void Begin(CoinBaselineWire.Receiver receiver, Guid wire, uint epoch, int floor,
            uint binding, Guid branch, ulong sequence)
        {
            failedInstall = null;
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

        internal void RequestRetry() { retryRequested = failedInstall != null; }

        internal bool RetryFailedInstall(EtgMultiplayerPlugin scope, byte[] packet, out byte[] payload)
        {
            payload = null;
            if (!retryRequested || failedInstall == null || failedInstall.sequence != BitConverter.ToUInt64(packet, 8)
                || failedInstall.floor != BitConverter.ToInt32(packet, 24) || !IsCurrent(scope, failedInstall)) return false;
            payload = failedInstall.payload;
            return true;
        }

        internal void ApplyPending(EtgMultiplayerPlugin scope, EtgMultiplayerCurrencyState currencyState)
        {
            retryRequested = false;
            failedInstall = pendingCoinSnapshot;
            ReleasePending();
            scope.ApplyPendingCoinSnapshot(failedInstall.payload);
            if (currencyState.incomeBaselineInstalled) failedInstall = null;
        }
    }
}
