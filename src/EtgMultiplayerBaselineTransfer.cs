using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // P4 (plan 10.3): per-peer transfers for the goop cell baseline.
    //
    // The snapshot itself is cut once into an immutable ordered datagram list (Begin, N x Chunk,
    // End) and shared by every transfer; what is per peer is the CURSOR.  A slow peer therefore
    // only stalls its own transfer while the others keep draining, which is what plan 10.2 means
    // by "a slow end must not drag the other ends".
    //
    // The cursor only advances when the SDK took the datagram (Sent / BufferConsumed).  A
    // WouldBlock neither advances nor deletes (plan 9.6 / T17), NotConnected suspends the
    // transfer until recovery re-opens it, and Failed / InvalidPacket releases it outright.
    //
    // Snapshot storage is bounded separately from the per-peer submission window.
    //   Layer 1 - a sliding window of datagrams, including their envelope bytes, is declared
    //             to the governor. Accepted datagrams free space for the next fragments.
    //   Layer 2 - the not-yet-installed window.  One unconfirmed transfer per peer: it retires
    //             only when the receiver reports BaselineApplied for that transfer id, or when
    //             UnconfirmedRetireSeconds passes without one.  Folding both layers into a single
    //             ReleaseBudget would report "handed to the SDK" as "installed on the peer".
    // Finer receive credit (per-chunk credit) needs a wire change and would move
    // WireProtocol.Revision, so this round has exactly one receive-side credit: the whole-snapshot
    // BaselineApplied receipt.
    internal sealed class BaselineTransferTracker
    {
        // How long an unconfirmed or suspended transfer retains its snapshot after last progress.
        // Matches the sender's 30s reserve cache: after that the receiver's repair
        // path asks for a new snapshot anyway, so holding the window buys nothing.
        internal const double UnconfirmedRetireSeconds = 30.0;
        internal const int SubmitWindowBytes = 64 * 1024;
        internal const int MaxEndProbes = 5;

        internal sealed class Snapshot
        {
            internal byte[][] datagrams;
            internal long bytes;
            internal int floor;
            internal int references;
        }

        internal enum Verdict
        {
            Idle = 0,
            Send = 1,
            Suspended = 2,
            Complete = 3,
            Probe = 4
        }

        internal sealed class Transfer
        {
            public PeerHandle handle;
            public int streamPeer;
            public uint transferId;
            public int floorEpoch;
            public byte[][] datagrams;
            public int cursor;
            public int acceptedDatagrams;
            public long bytesAccepted;
            public long bytesRemaining;
            public double openedSeconds;
            public double lastProgressSeconds;
            public bool suspended;
            public int wouldBlocks;
            internal Snapshot snapshot;
            internal int nextToStage;
            internal int envelopeBytes;
            internal int stagedPendingBytes;
            internal int endProbes;
            internal double nextProbeSeconds;

            internal bool ProbeDue(double nowSeconds)
            {
                return endProbes < MaxEndProbes && nowSeconds >= nextProbeSeconds;
            }

            internal byte[] Current
            {
                get { return cursor < datagrams.Length ? datagrams[cursor] : null; }
            }

            internal bool Finished
            {
                get { return cursor >= datagrams.Length; }
            }

            internal int DatagramCount
            {
                get { return datagrams.Length; }
            }
        }

        private readonly FrameWorkGovernor governor;
        private readonly Dictionary<int, Transfer> byStreamPeer = new Dictionary<int, Transfer>();
        private readonly Dictionary<uint, Snapshot> snapshots = new Dictionary<uint, Snapshot>();
        private long snapshotBytes;
        internal long SnapshotBytes { get { return snapshotBytes; } }

        private long opened;
        private long superseded;
        private long refusedByPeerCap;
        private long refusedByWindow;
        private long refusedByCredit;
        private long malformedOpens;
        private long acceptedDatagrams;
        private long wouldBlocks;
        private long suspensions;
        private long completed;
        private long appliedReports;
        private long refusedReports;
        private long expiredRetires;
        private long abandoned;
        private long staleApplied;

        internal BaselineTransferTracker(FrameWorkGovernor governor)
        {
            this.governor = governor;
        }

        internal long Opened { get { return opened; } }
        internal long Superseded { get { return superseded; } }
        internal long RefusedByPeerCap { get { return refusedByPeerCap; } }
        internal long RefusedByWindow { get { return refusedByWindow; } }
        internal long RefusedByCredit { get { return refusedByCredit; } }
        internal long MalformedOpens { get { return malformedOpens; } }
        internal long AcceptedDatagrams { get { return acceptedDatagrams; } }
        internal long WouldBlocks { get { return wouldBlocks; } }
        internal long Suspensions { get { return suspensions; } }
        internal long Completed { get { return completed; } }
        internal long AppliedReports { get { return appliedReports; } }
        internal long RefusedReports { get { return refusedReports; } }
        internal long ExpiredRetires { get { return expiredRetires; } }
        internal long Abandoned { get { return abandoned; } }
        internal long StaleApplied { get { return staleApplied; } }

        internal int ActiveCount { get { return byStreamPeer.Count; } }

        internal long TotalRemainingBytes
        {
            get
            {
                long total = 0L;
                foreach (KeyValuePair<int, Transfer> entry in byStreamPeer) total += entry.Value.bytesRemaining;
                return total;
            }
        }

        internal long PendingBytes(int streamPeer)
        {
            Transfer transfer;
            if (byStreamPeer.TryGetValue(streamPeer, out transfer)) return transfer.bytesRemaining;
            return 0L;
        }

        internal bool IsUnconfirmed(int streamPeer)
        {
            Transfer transfer;
            if (!byStreamPeer.TryGetValue(streamPeer, out transfer)) return false;
            return transfer.Finished && !transfer.suspended;
        }

        internal bool TryGet(int streamPeer, out Transfer transfer)
        {
            return byStreamPeer.TryGetValue(streamPeer, out transfer);
        }

        internal bool HasTransfer(uint transferId)
        {
            foreach (KeyValuePair<int, Transfer> entry in byStreamPeer)
                if (entry.Value.transferId == transferId) return true;
            return false;
        }

        // Opens one transfer for `streamPeer` on an already-cut snapshot.  Returns false when the
        // caller must retry later; the reason is visible in the counters.
        internal bool TryOpen(PeerHandle handle, int streamPeer, uint transferId, int floorEpoch,
            List<byte[]> datagrams, double nowSeconds, int envelopeBytes = 0)
        {
            if (!handle.IsValid || streamPeer < 0 || streamPeer >= FrameWorkGovernor.WorkStreamPeers
                || transferId == 0 || envelopeBytes < 0 || envelopeBytes >= WireProtocol.DatagramBudget
                || datagrams == null || datagrams.Count == 0)
            {
                malformedOpens++;
                return false;
            }
            long total = 0;
            for (int i = 0; i < datagrams.Count; i++)
            {
                if (datagrams[i] == null || datagrams[i].Length == 0
                    || datagrams[i].Length > WireProtocol.DatagramBudget - envelopeBytes)
                {
                    malformedOpens++;
                    return false;
                }
                total += datagrams[i].Length;
                if (total > FrameWorkGovernor.MaxBulkTransferBytes)
                {
                    refusedByWindow++;
                    return false;
                }
            }
            Transfer existing;
            if (byStreamPeer.TryGetValue(streamPeer, out existing))
            {
                // Layer 2: one unconfirmed transfer per peer.  A fresh cut replaces the old one
                // only when the floor moved, when the old transfer is already suspended (the
                // connection went away and recovery will re-cut), or when it finished sending
                // and nobody confirmed it inside the retire window.  Otherwise the caller waits
                // for the receipt - that is the receive credit we have.
                bool floorMoved = existing.floorEpoch != floorEpoch || !existing.handle.Equals(handle);
                bool stalled = existing.suspended
                    || (existing.Finished && nowSeconds - existing.lastProgressSeconds > UnconfirmedRetireSeconds);
                if (!floorMoved && !stalled)
                {
                    refusedByCredit++;
                    return false;
                }
                if (stalled && !existing.suspended) expiredRetires++;
                Release(existing, false);
                superseded++;
            }
            Snapshot snapshot;
            if (snapshots.TryGetValue(transferId, out snapshot))
            {
                if (snapshot.floor != floorEpoch || snapshot.datagrams.Length != datagrams.Count)
                { malformedOpens++; return false; }
                for (int i = 0; i < datagrams.Count; i++)
                    if (!ReferenceEquals(snapshot.datagrams[i], datagrams[i]))
                    { malformedOpens++; return false; }
            }
            else
            {
                if (snapshotBytes + total > FrameWorkGovernor.BulkWindowBytes)
                { refusedByWindow++; return false; }
                snapshot = new Snapshot();
                snapshot.datagrams = datagrams.ToArray();
                snapshot.bytes = total;
                snapshot.floor = floorEpoch;
                snapshots.Add(transferId, snapshot);
                snapshotBytes += total;
            }
            snapshot.references++;
            Transfer transfer = new Transfer();
            transfer.handle = handle;
            transfer.streamPeer = streamPeer;
            transfer.transferId = transferId;
            transfer.floorEpoch = floorEpoch;
            transfer.snapshot = snapshot;
            transfer.datagrams = snapshot.datagrams;
            transfer.envelopeBytes = envelopeBytes;
            transfer.cursor = 0;
            transfer.bytesRemaining = total;
            transfer.openedSeconds = nowSeconds;
            transfer.lastProgressSeconds = nowSeconds;
            byStreamPeer[streamPeer] = transfer;
            if (!StageWindow(transfer, nowSeconds))
            {
                Release(transfer, false);
                return false;
            }
            opened++;
            return true;
        }

        // Only production is throttled by the local high-water mark. Already staged
        // fragments must remain drainable, otherwise the ledger cannot fall again.
        private bool StageWindow(Transfer transfer, double nowSeconds)
        {
            while (transfer.nextToStage < transfer.datagrams.Length)
            {
                int bytes = transfer.datagrams[transfer.nextToStage].Length + transfer.envelopeBytes;
                if (transfer.stagedPendingBytes + bytes > SubmitWindowBytes) break;
                if (!StageBytes(transfer, bytes, nowSeconds)) break;
                transfer.nextToStage++;
            }
            return transfer.cursor < transfer.nextToStage;
        }

        private bool StageBytes(Transfer transfer, int bytes, double nowSeconds)
        {
            if (governor.PeerPendingPaused(transfer.streamPeer)
                || !governor.TryNotePeerPendingBytes(transfer.streamPeer, bytes, nowSeconds))
            { refusedByPeerCap++; return false; }
            if (!governor.TryBeginBulkTransfer(bytes))
            {
                governor.ReleasePeerPendingBytes(transfer.streamPeer, bytes);
                refusedByWindow++;
                return false;
            }
            transfer.stagedPendingBytes += bytes;
            return true;
        }

        internal bool CanOpen(PeerHandle handle, int streamPeer, int floorEpoch)
        {
            Transfer transfer;
            return !byStreamPeer.TryGetValue(streamPeer, out transfer) || transfer.suspended
                || transfer.floorEpoch != floorEpoch || !transfer.handle.Equals(handle);
        }

        internal bool PrepareCurrent(int streamPeer, double nowSeconds)
        {
            Transfer transfer;
            if (!byStreamPeer.TryGetValue(streamPeer, out transfer) || transfer.suspended) return false;
            if (!transfer.Finished) return StageWindow(transfer, nowSeconds);
            return transfer.ProbeDue(nowSeconds) && (transfer.stagedPendingBytes != 0
                || StageBytes(transfer, transfer.datagrams[transfer.cursor - 1].Length + transfer.envelopeBytes, nowSeconds));
        }

        internal Verdict Peek(int streamPeer, out Transfer transfer, double nowSeconds = 0.0)
        {
            transfer = null;
            Transfer found;
            if (!byStreamPeer.TryGetValue(streamPeer, out found)) return Verdict.Idle;
            transfer = found;
            if (found.suspended) return Verdict.Suspended;
            if (found.Finished) return found.ProbeDue(nowSeconds) ? Verdict.Probe : Verdict.Complete;
            return Verdict.Send;
        }

        // The SDK took the datagram at the cursor: advance this peer's cursor only, and release
        // that datagram's bytes from the local pending-submit ledger.
        internal void NoteAccepted(int streamPeer, double nowSeconds)
        {
            Transfer transfer;
            if (!byStreamPeer.TryGetValue(streamPeer, out transfer)) return;
            if (transfer.Finished || transfer.suspended || transfer.cursor >= transfer.nextToStage) return;
            byte[] datagram = transfer.datagrams[transfer.cursor];
            int bytes = datagram.Length;
            transfer.cursor++;
            transfer.acceptedDatagrams++;
            transfer.bytesAccepted += bytes;
            transfer.bytesRemaining -= bytes;
            if (transfer.bytesRemaining < 0L) transfer.bytesRemaining = 0L;
            transfer.lastProgressSeconds = nowSeconds;
            acceptedDatagrams++;
            int wireBytes = bytes + transfer.envelopeBytes;
            transfer.stagedPendingBytes -= wireBytes;
            governor.ReleasePeerPendingBytes(streamPeer, wireBytes);
            governor.EndBulkTransfer(wireBytes);
            StageWindow(transfer, nowSeconds);
            if (transfer.Finished)
            {
                completed++;
                transfer.nextProbeSeconds = nowSeconds + 1.0;
            }
        }

        // A repeated End asks for the original receipt without reopening the
        // snapshot, moving the cursor, or renewing its 30s credit. Even a blocked
        // probe spends one attempt. Normal cadence: 1, 3, 7, 15, 23 seconds.
        internal void NoteEndProbe(Transfer transfer, double nowSeconds)
        {
            ReleaseStaged(transfer);
            transfer.endProbes++;
            transfer.nextProbeSeconds = nowSeconds + Math.Min(8, 1 << transfer.endProbes);
        }

        internal void NoteWouldBlock(int streamPeer)
        {
            Transfer transfer;
            if (!byStreamPeer.TryGetValue(streamPeer, out transfer)) return;
            transfer.wouldBlocks++;
            wouldBlocks++;
        }

        // The connection is gone: release staged bytes immediately. Keep the snapshot only
        // until recovery replaces it, explicit cleanup abandons it, or its timeout expires.
        internal void NoteNotConnected(int streamPeer)
        {
            Transfer transfer;
            if (!byStreamPeer.TryGetValue(streamPeer, out transfer)) return;
            if (transfer.suspended) return;
            transfer.suspended = true;
            ReleaseStaged(transfer);
            governor.ClearStreamWaiting(FrameWorkGovernor.WorkClassBaseline, streamPeer);
            transfer.nextToStage = transfer.cursor;
            suspensions++;
        }

        internal void NoteFailed(int streamPeer)
        {
            Transfer transfer;
            if (!byStreamPeer.TryGetValue(streamPeer, out transfer)) return;
            // Release already books the abandonment - do not count it twice.
            Release(transfer, true);
        }

        // Receiver receipt (MsgGoopBaselineApplied).  A receipt for an older transfer must not
        // retire the current one.
        internal bool NoteApplied(int streamPeer, uint transferId)
        {
            Transfer transfer;
            if (!byStreamPeer.TryGetValue(streamPeer, out transfer)) return false;
            if (transfer.transferId != transferId)
            {
                staleApplied++;
                return false;
            }
            Release(transfer, false);
            appliedReports++;
            return true;
        }

        internal bool NoteApplied(PeerHandle handle, int streamPeer, uint transferId, int floorEpoch)
        {
            Transfer transfer;
            if (!byStreamPeer.TryGetValue(streamPeer, out transfer) || !transfer.handle.Equals(handle)
                || transfer.floorEpoch != floorEpoch || transfer.suspended || !transfer.Finished)
            { staleApplied++; return false; }
            return NoteApplied(streamPeer, transferId);
        }

        // Receiver install-refusal receipt (MsgGoopBaselineApplied with BaselineRefusedCells).
        // Releases this peer's reserved transfer slot immediately so a follow-up repair request
        // does not wait out UnconfirmedRetireSeconds, while keeping refusal metrics separate
        // from AppliedReports.
        internal bool NoteRefused(PeerHandle handle, int streamPeer, uint transferId, int floorEpoch)
        {
            Transfer transfer;
            if (!byStreamPeer.TryGetValue(streamPeer, out transfer) || !transfer.handle.Equals(handle)
                || transfer.floorEpoch != floorEpoch || transfer.suspended
                || transfer.transferId != transferId)
            { staleApplied++; return false; }
            Release(transfer, false);
            refusedReports++;
            return true;
        }

        internal void AbandonPeer(PeerHandle handle)
        {
            for (int slot = 0; slot < FrameWorkGovernor.WorkStreamPeers; slot++)
            {
                Transfer transfer;
                if (byStreamPeer.TryGetValue(slot, out transfer) && transfer.handle.Equals(handle))
                    Release(transfer, true);
            }
        }

        internal void Abandon(int streamPeer)
        {
            Transfer transfer;
            if (!byStreamPeer.TryGetValue(streamPeer, out transfer)) return;
            // Release books the abandonment itself - counting it here as well would double
            // it for every abandoned transfer.
            Release(transfer, true);
        }

        internal void AbandonAll()
        {
            if (byStreamPeer.Count == 0) return;
            for (int slot = 0; slot < FrameWorkGovernor.WorkStreamPeers; slot++) Abandon(slot);
        }

        // Neither a lost Applied receipt nor a connection that never recovers may retain
        // snapshot storage indefinitely.
        internal void Expire(double nowSeconds)
        {
            for (int slot = 0; slot < FrameWorkGovernor.WorkStreamPeers; slot++)
            {
                Transfer transfer;
                if (!byStreamPeer.TryGetValue(slot, out transfer)) continue;
                if (!transfer.suspended && !transfer.Finished) continue;
                if (nowSeconds - transfer.lastProgressSeconds <= UnconfirmedRetireSeconds) continue;
                Release(transfer, false);
                expiredRetires++;
            }
        }

        private void Release(Transfer transfer, bool abandonedTransfer)
        {
            if (abandonedTransfer) this.abandoned++;
            ReleaseStaged(transfer);
            governor.ClearStreamWaiting(FrameWorkGovernor.WorkClassBaseline, transfer.streamPeer);
            transfer.bytesRemaining = 0L;
            transfer.snapshot.references--;
            if (transfer.snapshot.references == 0)
            {
                snapshotBytes -= transfer.snapshot.bytes;
                snapshots.Remove(transfer.transferId);
            }
            byStreamPeer.Remove(transfer.streamPeer);
        }

        private void ReleaseStaged(Transfer transfer)
        {
            if (transfer.stagedPendingBytes == 0) return;
            governor.ReleasePeerPendingBytes(transfer.streamPeer, transfer.stagedPendingBytes);
            governor.EndBulkTransfer(transfer.stagedPendingBytes);
            transfer.stagedPendingBytes = 0;
        }
    }

    // P4 (plan 10.5): the checkpoint channel is Reliable (opcode 0x0E is a Bulk/Reliable row), so on
    // either Steam backend a chunk that does not make it inside the connection is retransmitted by
    // the SDK itself.  Re-sending the whole checkpoint from a timer is then exactly the kind of
    // duplicate transport retry the plan allows to drop: it costs bandwidth and the receiver has to
    // re-verify every duplicate byte. The application keeps the first pass and UDP retries;
    // reliable Steam transports retain the slow retry for a lost receipt.
    internal static class CheckpointRetryPolicy
    {
        // How long after a completed pass a repeat is still allowed on a healthy Steam
        // connection.  Only a lost receipt can need it, so it is paced in seconds instead of the
        // 0.1s send cadence.
        internal const double RepeatPassIntervalSeconds = 3.0;

        internal static bool AllowRepeatPass(bool reliableTransport, bool connectionHealthy, double secondsSincePassCompleted)
        {
            if (!reliableTransport) return true;
            if (!connectionHealthy) return true;
            return secondsSincePassCompleted >= RepeatPassIntervalSeconds;
        }
    }
}
