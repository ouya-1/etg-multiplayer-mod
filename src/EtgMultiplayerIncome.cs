using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // R3 income commit and wallet application (plan 6.2/6.3).
    //
    // The shipped C implementation credited a wallet with the per-grant
    // `amount` and deduplicated with a bounded set of grant ids.  Two things
    // followed from that: a lost grant could only be repaired by a snapshot that
    // guessed the delta, and a receiver whose grant died at the dedup-set
    // boundary could be credited twice.  R3 replaces both with one monotonic
    // commit per branch:
    //   * the host publishes `cumulativeEarned` plus a covering `commitSeq`;
    //   * a receiver adds exactly `cumulativeEarned - inMemoryAppliedEarned`;
    //   * an already-covered commit never credits again, and a *lower*
    //     cumulative behind a higher commit is an error, never a debit.
    // The two watermarks (in-memory vs durable) exist because the native wallet
    // is written first and the journal afterwards: an ACK must not claim durable
    // progress that the file does not have yet.
    //
    // UnityEngine-free on purpose: the same source is compiled into the plugin
    // and into the offline contract suite.

    public static class IncomeOutcome
    {
        public const byte Rejected = 0;        // malformed / wrong namespace
        public const byte Covered = 1;         // commit already applied: no delta
        public const byte Applied = 2;         // delta handed to the caller
        public const byte PendingNotReady = 3; // no player / baseline not installed
        public const byte ProtocolError = 4;   // same commit, different content
        public const byte RecoverRequired = 5; // higher commit, lower cumulative
        public const byte StaleBranch = 6;     // commit from a rolled-back branch

        public static string Name(byte outcome)
        {
            switch (outcome)
            {
                case Covered: return "Covered";
                case Applied: return "Applied";
                case PendingNotReady: return "PendingNotReady";
                case ProtocolError: return "ProtocolError";
                case RecoverRequired: return "RecoverRequired";
                case StaleBranch: return "StaleBranch";
                default: return "Rejected";
            }
        }
    }

    // Plan 6.1: the host-verified identity of one coin's origin.  Token dedup
    // only stops one endpoint from repeating itself; two origins observing the
    // same native event are caught by the source event plus ordinal.
    public struct CoinOrigin : IEquatable<CoinOrigin>
    {
        public ulong SourceEventId;
        public uint Ordinal;

        public CoinOrigin(ulong sourceEventId, uint ordinal)
        {
            SourceEventId = sourceEventId;
            Ordinal = ordinal;
        }

        public bool IsValid { get { return SourceEventId != 0UL; } }

        public bool Equals(CoinOrigin other)
        {
            return SourceEventId == other.SourceEventId && Ordinal == other.Ordinal;
        }

        public override bool Equals(object other)
        {
            return other is CoinOrigin && Equals((CoinOrigin)other);
        }

        public override int GetHashCode()
        {
            return unchecked((int)(SourceEventId * 2654435761UL) ^ (int)Ordinal * 40503);
        }

        public override string ToString()
        {
            return "src=" + SourceEventId + "#" + Ordinal;
        }
    }

    public struct IncomeCommit
    {
        public Guid BranchId;
        public ulong CommitSeq;
        public long CumulativeEarned;
        public ulong SourceEventId;
        public uint Ordinal;
        public uint CoinId;
        public uint ContentHash;
        public byte CollectorSlot;
        public uint TerminalRevision;

        public CoinOrigin Origin { get { return new CoinOrigin(SourceEventId, Ordinal); } }

        public bool IsValid
        {
            get
            {
                return BranchId != Guid.Empty && CommitSeq != 0UL && CumulativeEarned >= 0L
                    && ContentHash != 0u;
            }
        }

        public override string ToString()
        {
            return "branch=" + WireSessionKey.ShortId(BranchId) + " commit=" + CommitSeq
                + " cumulative=" + CumulativeEarned + " coin=" + CoinId
                + " source=" + SourceEventId + " hash=" + ContentHash.ToString("X8");
        }
    }

    public struct IncomeApplyResult
    {
        public byte Outcome;
        public long Delta;         // amount the caller must add to the native wallet
        public bool NeedsPersist;  // the in-memory watermark moved: journal required
        public string Reason;
    }

    public static class PersistState
    {
        public const byte Clean = 0;
        public const byte Dirty = 1;      // in-memory applied ahead of the file
        public const byte Persisting = 2;
        public const byte Failed = 3;     // bounded retries exhausted
    }

    // One participant's cumulative-authority view.  `InMemory*` is what the
    // native wallet already reflects; `Durable*` is what the last completed
    // journal covers.  The gap between them is exactly the work the I/O queue
    // owes, and it is what a DurableApplied ACK is allowed to report.
    public sealed class WalletApplication
    {
        public Guid Participant;
        public Guid BranchId;
        public ulong InMemoryAppliedCommit;
        public long InMemoryAppliedEarned;
        public ulong DurableAppliedCommit;
        public long DurableAppliedEarned;
        public uint WalletRevision;
        public byte Persist = PersistState.Clean;
        public Guid PendingBaselineId;
        public long DeltaSincePersist;

        public long OutstandingDurableDelta
        {
            get { return InMemoryAppliedEarned - DurableAppliedEarned; }
        }

        public void Reset(Guid participant, Guid branchId)
        {
            Participant = participant;
            BranchId = branchId;
            InMemoryAppliedCommit = 0UL;
            InMemoryAppliedEarned = 0L;
            DurableAppliedCommit = 0UL;
            DurableAppliedEarned = 0L;
            WalletRevision++;
            Persist = PersistState.Clean;
            DeltaSincePersist = 0L;
        }

        // Adopt a checkpoint/join baseline: both watermarks, because the file
        // and the wallet were installed from the same immutable snapshot.
        public void AdoptBaseline(ulong commitSeq, long cumulativeEarned, Guid baselineId)
        {
            InMemoryAppliedCommit = commitSeq;
            InMemoryAppliedEarned = cumulativeEarned;
            DurableAppliedCommit = commitSeq;
            DurableAppliedEarned = cumulativeEarned;
            PendingBaselineId = baselineId;
            WalletRevision++;
            Persist = PersistState.Clean;
            DeltaSincePersist = 0L;
        }

        // A network baseline is installed in memory, not restored from a file.
        // Only completion of the journal write may promote its durable watermark.
        public void AdoptPendingBaseline(ulong commitSeq, long cumulativeEarned, Guid baselineId)
        {
            InMemoryAppliedCommit = commitSeq;
            InMemoryAppliedEarned = cumulativeEarned;
            PendingBaselineId = baselineId;
            WalletRevision++;
            Persist = PersistState.Dirty;
            DeltaSincePersist = InMemoryAppliedEarned - DurableAppliedEarned;
        }

        // Lower the durable watermark to what a lagging journal really covers.
        // Only the durable layer may move; the native wallet is untouched, so
        // this can never re-credit or un-credit anything - it only stops an ACK
        // from claiming file progress that does not exist yet.
        public void AdoptDurableWatermark(ulong commitSeq, long cumulativeEarned)
        {
            DurableAppliedCommit = commitSeq;
            DurableAppliedEarned = cumulativeEarned;
            DeltaSincePersist = InMemoryAppliedEarned - DurableAppliedEarned;
            Persist = PersistState.Dirty;
            WalletRevision++;
        }

        public void MarkPersistStarted()
        {
            if (Persist == PersistState.Dirty || Persist == PersistState.Failed) Persist = PersistState.Persisting;
        }

        public void MarkPersistCompleted(ulong commitSeq, long cumulativeEarned)
        {
            DurableAppliedCommit = commitSeq;
            DurableAppliedEarned = cumulativeEarned;
            DeltaSincePersist = 0L;
            Persist = PersistState.Clean;
            WalletRevision++;
        }

        public void MarkPersistFailed()
        {
            Persist = PersistState.Failed;
        }

        public string Describe()
        {
            return "participant=" + WireSessionKey.ShortId(Participant)
                + " mem=" + InMemoryAppliedCommit + "/" + InMemoryAppliedEarned
                + " durable=" + DurableAppliedCommit + "/" + DurableAppliedEarned
                + " rev=" + WalletRevision + " persist=" + Persist
                + " outstanding=" + OutstandingDurableDelta;
        }
    }

    // The decision function the product calls for every grant and every ledger
    // snapshot.  It never touches the wallet: it reports the delta and whether
    // the in-memory watermark moved.
    public static class IncomeApplicator
    {
        // `ready` is false while there is no player, the floor is loading or the
        // baseline of this branch is not installed: the commit is then kept
        // pending instead of being applied to a wallet that is not there.
        public static IncomeApplyResult Apply(WalletApplication wallet, IncomeCommit commit, bool ready)
        {
            IncomeApplyResult result = new IncomeApplyResult();
            result.Reason = "";
            if (wallet == null || !commit.IsValid)
            {
                result.Outcome = IncomeOutcome.Rejected;
                result.Reason = "invalid-commit";
                return result;
            }
            if (wallet.BranchId != Guid.Empty && !wallet.BranchId.Equals(commit.BranchId))
            {
                // A commit from another branch: adopting it would resurrect
                // rolled-back income.
                result.Outcome = IncomeOutcome.StaleBranch;
                result.Reason = "branch-mismatch";
                return result;
            }
            if (commit.CommitSeq == wallet.InMemoryAppliedCommit)
            {
                if (commit.CumulativeEarned != wallet.InMemoryAppliedEarned)
                {
                    result.Outcome = IncomeOutcome.ProtocolError;
                    result.Reason = "same-commit-different-cumulative";
                    return result;
                }
                result.Outcome = IncomeOutcome.Covered;
                // Covered in memory is not covered on disk: a duplicate must be
                // allowed to retry the journal instead of crediting again.
                result.NeedsPersist = wallet.Persist == PersistState.Dirty || wallet.Persist == PersistState.Failed;
                return result;
            }
            if (commit.CommitSeq < wallet.InMemoryAppliedCommit)
            {
                result.Outcome = IncomeOutcome.Covered;
                result.NeedsPersist = wallet.Persist == PersistState.Dirty || wallet.Persist == PersistState.Failed;
                result.Reason = "older-commit-covered";
                return result;
            }
            // A higher commit must never carry a lower cumulative: that is not a
            // spend (spending is a native personal balance change), it is an
            // authority inconsistency, and subtracting would destroy real money.
            if (commit.CumulativeEarned < wallet.InMemoryAppliedEarned)
            {
                result.Outcome = IncomeOutcome.RecoverRequired;
                result.Reason = "cumulative-regression";
                return result;
            }
            long delta = commit.CumulativeEarned - wallet.InMemoryAppliedEarned;
            if (!ready)
            {
                result.Outcome = IncomeOutcome.PendingNotReady;
                result.Delta = 0L;
                result.Reason = "not-ready";
                return result;
            }
            if (delta == 0L)
            {
                // The commit advanced without new income: record the watermark
                // so a later snapshot does not re-apply the same span.
                wallet.InMemoryAppliedCommit = commit.CommitSeq;
                wallet.DeltaSincePersist = 0L;
                wallet.Persist = PersistState.Dirty;
                result.Outcome = IncomeOutcome.Applied;
                result.Delta = 0L;
                result.NeedsPersist = true;
                return result;
            }
            wallet.InMemoryAppliedCommit = commit.CommitSeq;
            wallet.InMemoryAppliedEarned = commit.CumulativeEarned;
            wallet.DeltaSincePersist += delta;
            wallet.Persist = PersistState.Dirty;
            result.Outcome = IncomeOutcome.Applied;
            result.Delta = delta;
            result.NeedsPersist = true;
            return result;
        }
    }

    // Host side: one monotonic commit per branch.  The ledger keeps the
    // authoritative cumulative per participant and hands out commits; a
    // participant that joined later is authorized at the join baseline, never by
    // deriving from a current balance.
    //
    // Source dedup (plan 6.4 rule 6): the business key of a mint is
    // `(sourceEventId, ordinal)`, not the datagram that carried it.  A repeated
    // key is answered with the commit that already paid it; a repeated key with
    // a different payload is a conflict and never mints.  The memory is bounded
    // and may only shrink behind a cut - at capacity the ledger refuses to mint
    // and asks for a baseline instead of evicting a record an old announce could
    // still duplicate.
    public sealed class IncomeLedger
    {
        public const int MaxParticipants = 4;
        public const int SourceHistoryCapacity = 4096;

        private struct Entry
        {
            public Guid Participant;
            public long Cumulative;
            public bool Authorized;
            public ulong JoinCommit;
            public long JoinBaseline;
        }

        private readonly List<Entry> entries = new List<Entry>();
        private readonly Dictionary<CoinOrigin, IncomeCommit> sourceHistory =
            new Dictionary<CoinOrigin, IncomeCommit>();
        private readonly List<CoinOrigin> sourceOrder = new List<CoinOrigin>();
        public Guid BranchId;
        public ulong CommitSeq;
        public ulong NextSourceEventId = 1UL;
        public long TotalCommitted;
        public long CommitsPublished;
        public long DuplicateSourceEvents;
        public long SourceConflicts;
        public long SourceHistoryEvictions;
        public long HistoryHolds;
        public long BaselineRequests;
        public long ParticipantCapRejections;
        public ulong CutCommitSeq;      // commits <= cut are covered by a baseline

        public int Count { get { return entries.Count; } }
        public int SourceHistoryCount { get { return sourceHistory.Count; } }
        public ulong CurrentCommit { get { return CommitSeq; } }
        public bool AtSourceCapacity { get { return sourceHistory.Count >= SourceHistoryCapacity; } }

        public void Reset(Guid branchId)
        {
            entries.Clear();
            sourceHistory.Clear();
            sourceOrder.Clear();
            BranchId = branchId;
            CommitSeq = 0UL;
            TotalCommitted = 0L;
            NextSourceEventId = 1UL;
            CutCommitSeq = 0UL;
        }

        public bool TryGet(Guid participant, out long cumulative, out bool authorized, out long joinBaseline)
        {
            for (int i = 0; i < entries.Count; i++)
                if (entries[i].Participant == participant)
                {
                    cumulative = entries[i].Cumulative;
                    authorized = entries[i].Authorized;
                    joinBaseline = entries[i].JoinBaseline;
                    return true;
                }
            cumulative = 0L;
            authorized = false;
            joinBaseline = 0L;
            return false;
        }

        // A new participant in the same run is authorized for the whole team
        // income of this run (the shipped policy), recorded as a join baseline so
        // it cannot be re-derived from a later balance.
        public bool AuthorizeJoiner(Guid participant, out long joinBaseline, out ulong joinCommit)
        {
            joinBaseline = TotalCommitted;
            joinCommit = CommitSeq;
            for (int i = 0; i < entries.Count; i++)
                if (entries[i].Participant == participant)
                {
                    entries[i] = BuildEntry(participant, entries[i].Cumulative, true, joinCommit, joinBaseline);
                    return true;
                }
            if (entries.Count >= MaxParticipants)
            {
                ParticipantCapRejections++;
                joinBaseline = 0L;
                joinCommit = 0UL;
                return false;
            }
            entries.Add(BuildEntry(participant, joinBaseline, true, joinCommit, joinBaseline));
            return true;
        }

        // The host validates the source event and advances every participant's
        // cumulative by the authoritative amount in one commit.  The amount is
        // the host's number: a client-reported value never reaches this call.
        public bool TryCommit(long amount, uint coinId, byte collectorSlot, CoinOrigin origin,
            uint contentHash, out IncomeCommit commit)
        {
            commit = new IncomeCommit();
            if (amount <= 0L || !origin.IsValid || contentHash == 0u) return false;
            IncomeCommit previous;
            if (sourceHistory.TryGetValue(origin, out previous))
            {
                // Same business key.  The caller answers the sender with the
                // first result; a different payload is a conflict, never a mint.
                if (previous.ContentHash != contentHash || previous.CumulativeEarned != TotalCommitted
                    || previous.CoinId != coinId)
                {
                    SourceConflicts++;
                }
                else
                {
                    DuplicateSourceEvents++;
                }
                return false;
            }
            if (AtSourceCapacity && !EvictBehindCut())
            {
                // No proven cut: refuse to mint rather than forget a record an
                // old announce could still replay.
                HistoryHolds++;
                BaselineRequests++;
                return false;
            }
            CommitSeq++;
            if (CommitSeq == 0UL) CommitSeq = 1UL; // never reuse a commit number
            TotalCommitted += amount;
            for (int i = 0; i < entries.Count; i++)
            {
                Entry entry = entries[i];
                if (!entry.Authorized) continue;
                entry.Cumulative += amount;
                entries[i] = entry;
            }
            commit.BranchId = BranchId;
            commit.CommitSeq = CommitSeq;
            commit.CumulativeEarned = TotalCommitted;
            commit.CoinId = coinId;
            commit.CollectorSlot = collectorSlot;
            commit.SourceEventId = origin.SourceEventId;
            commit.Ordinal = origin.Ordinal;
            commit.ContentHash = contentHash;
            sourceHistory[origin] = commit;
            sourceOrder.Add(origin);
            CommitsPublished++;
            return true;
        }

        // A duplicate announce is answered with the commit that already paid it,
        // so the sender can finish its transaction instead of retrying forever.
        public bool TryGetSourceCommit(CoinOrigin origin, out IncomeCommit commit)
        {
            return sourceHistory.TryGetValue(origin, out commit);
        }

        // Compaction is only legal behind a proven cut, exactly like the coin
        // terminal ledger: the caller must show that no announce older than this
        // commit can still arrive (baseline or terminated prefix).
        public int CompactSourceHistory(ulong cutCommitSeq)
        {
            if (cutCommitSeq <= CutCommitSeq) return 0;
            CutCommitSeq = cutCommitSeq;
            int removed = 0;
            for (int i = sourceOrder.Count - 1; i >= 0; i--)
            {
                IncomeCommit committed;
                if (!sourceHistory.TryGetValue(sourceOrder[i], out committed))
                {
                    sourceOrder.RemoveAt(i);
                    continue;
                }
                if (committed.CommitSeq > cutCommitSeq) continue;
                sourceHistory.Remove(sourceOrder[i]);
                sourceOrder.RemoveAt(i);
                removed++;
            }
            return removed;
        }

        private bool EvictBehindCut()
        {
            if (CutCommitSeq == 0UL) return false;
            return CompactSourceHistory(CutCommitSeq) > 0;
        }

        public ulong NextSourceEvent()
        {
            ulong id = NextSourceEventId++;
            if (NextSourceEventId == 0UL) NextSourceEventId = 1UL;
            return id;
        }

        public void NoteDuplicateSourceEvent() { DuplicateSourceEvents++; }

        private static Entry BuildEntry(Guid participant, long cumulative, bool authorized,
            ulong joinCommit, long joinBaseline)
        {
            Entry entry = new Entry();
            entry.Participant = participant;
            entry.Cumulative = cumulative;
            entry.Authorized = authorized;
            entry.JoinCommit = joinCommit;
            entry.JoinBaseline = joinBaseline;
            return entry;
        }
    }

    public static class DeliveryState
    {
        public const byte Pending = 0;
        public const byte InFlight = 1;
        public const byte Acked = 2;       // business result received
        public const byte Durable = 3;     // receiver persisted it
        public const byte Disconnected = 4;
    }

    // Host side: per-receiver delivery of one commit.  An ACK closes exactly one
    // receiver's delivery; a disconnect does not count as an acknowledgement.
    public sealed class PendingIncomeDelivery
    {
        public ulong CommitSeq;
        public long CumulativeEarned;
        public uint CoinId;
        public byte CollectorSlot;
        public byte Slot;              // which receiver this delivery is owed to
        public volatile int State;
        public int Attempts;
        public float NextRetryAt;
        public Guid Incarnation;

        public PendingIncomeDelivery(ulong commitSeq, long cumulativeEarned, uint coinId, byte collectorSlot)
        {
            CommitSeq = commitSeq;
            CumulativeEarned = cumulativeEarned;
            CoinId = coinId;
            CollectorSlot = collectorSlot;
            State = DeliveryState.Pending;
        }
    }

    // Coin terminal states (plan 6.5): Grounded -> Collected | Expired.  The
    // terminal memory is a bounded interval set plus the host's live baseline
    // cut: a record may only leave the set after the cut proves that an old
    // datagram is already refused, never by random eviction.
    public static class CoinTerminalState
    {
        public const byte Grounded = 1;
        public const byte Collected = 3;
        public const byte Expired = 4;

        public static string Name(byte state)
        {
            switch (state)
            {
                case Grounded: return "Grounded";
                case Collected: return "Collected";
                case Expired: return "Expired";
                default: return "Unknown";
            }
        }
    }

    public sealed class CoinTerminalLedger
    {
        public struct Record
        {
            public uint CoinId;
            public byte State;
            public uint Revision;
            public ulong CommitSeq;
            public bool AuthoritativeTerminal;
        }

        public const int Capacity = 4096;

        private readonly Dictionary<uint, Record> records = new Dictionary<uint, Record>();
        private readonly List<uint> order = new List<uint>();
        private uint nextRevision = 1;
        public bool RevisionExhausted { get { return nextRevision == 0u; } }

        internal static CoinTerminalLedger CreateNamespace()
        {
            return new CoinTerminalLedger { nextRevision = 2, CutRevision = 1 };
        }
        public uint CutRevision;          // every revision <= cut is covered by a baseline
        public long ExpiredCount;
        public long CollectedCount;
        public long DuplicateTerminals;
        public long CapacityHolds;
        public long BaselineRequests;

        public int Count { get { return records.Count; } }
        public bool AtCapacity { get { return records.Count >= Capacity; } }

        public bool TryGet(uint coinId, out byte state, out uint revision)
        {
            Record record;
            if (records.TryGetValue(coinId, out record))
            {
                state = record.State;
                revision = record.Revision;
                return true;
            }
            state = 0;
            revision = 0u;
            return false;
        }

        // 0 when the coin is unknown: the caller must not treat "no record" as
        // "revision zero is valid".
        public uint RevisionOf(uint coinId)
        {
            Record record;
            return records.TryGetValue(coinId, out record) ? record.Revision : 0u;
        }

        public List<KeyValuePair<uint, Record>> SnapshotRecords()
        {
            List<KeyValuePair<uint, Record>> copy = new List<KeyValuePair<uint, Record>>(records.Count);
            foreach (KeyValuePair<uint, Record> pair in records) copy.Add(pair);
            return copy;
        }

        public bool IsTerminal(uint coinId)
        {
            Record record;
            return records.TryGetValue(coinId, out record) && record.State != CoinTerminalState.Grounded;
        }

        // First terminal wins.  A later terminal for the same coin is recorded
        // as a duplicate instead of replacing the first decision, so a late
        // Spawn/Adopt can never revive or re-decide the coin.
        public bool MarkTerminal(uint coinId, byte state, ulong commitSeq)
        {
            Record existing;
            if (records.TryGetValue(coinId, out existing))
            {
                if (existing.State != CoinTerminalState.Grounded)
                {
                    DuplicateTerminals++;
                    return false;
                }
                if (!CanAllocateRevision()) return false;
                existing.State = state;
                existing.Revision = nextRevision++;
                existing.CommitSeq = commitSeq;
                records[coinId] = existing;
                if (state == CoinTerminalState.Collected) CollectedCount++; else ExpiredCount++;
                return true;
            }
            if (AtCapacity)
            {
                // No room: ask for a baseline instead of evicting a live
                // terminal record (which would let an old datagram through).
                CapacityHolds++;
                BaselineRequests++;
                return false;
            }
            if (!CanAllocateRevision()) return false;
            Record record = new Record();
            record.CoinId = coinId;
            record.State = state;
            record.Revision = nextRevision++;
            record.CommitSeq = commitSeq;
            records[coinId] = record;
            order.Add(coinId);
            if (state == CoinTerminalState.Collected) CollectedCount++; else ExpiredCount++;
            return true;
        }

        public bool CanMarkTerminal(uint coinId)
        {
            Record record;
            return coinId != 0u && nextRevision != 0u
                && (records.TryGetValue(coinId, out record)
                    ? record.State == CoinTerminalState.Grounded : !AtCapacity);
        }

        public bool CanInstallTerminal(uint coinId, byte state, uint revision)
        {
            if (coinId == 0u || revision == 0u
                || (state != CoinTerminalState.Collected && state != CoinTerminalState.Expired)) return false;
            Record record;
            if (!records.TryGetValue(coinId, out record)) return !AtCapacity;
            if (record.State == CoinTerminalState.Grounded) return revision > record.Revision;
            return record.State == state && (!record.AuthoritativeTerminal || record.Revision == revision);
        }

        // A receiver's provisional counter is not the host's compaction order.
        // Once installed, both the terminal decision and its wire revision are immutable.
        public bool InstallTerminal(uint coinId, byte state, uint revision)
        {
            if (coinId == 0u || revision == 0u
                || (state != CoinTerminalState.Collected && state != CoinTerminalState.Expired)) return false;
            Record record;
            bool found = records.TryGetValue(coinId, out record);
            if (found && record.State == CoinTerminalState.Grounded && revision <= record.Revision) return false;
            if (found && record.State != CoinTerminalState.Grounded)
            {
                if (record.State != state) return false;
                if (record.AuthoritativeTerminal) return record.Revision == revision;
            }
            if (!found && AtCapacity)
            {
                CapacityHolds++;
                BaselineRequests++;
                return false;
            }
            if (!found || record.State == CoinTerminalState.Grounded)
            {
                if (state == CoinTerminalState.Collected) CollectedCount++; else ExpiredCount++;
            }
            record.CoinId = coinId;
            record.State = state;
            record.Revision = revision;
            record.AuthoritativeTerminal = true;
            records[coinId] = record;
            if (!found) order.Add(coinId);
            AdvanceRevision(revision);
            return true;
        }

        private bool CanAllocateRevision()
        {
            if (nextRevision != 0u) return true;
            CapacityHolds++;
            BaselineRequests++;
            return false;
        }

        private void AdvanceRevision(uint revision)
        {
            // Zero is an exhausted counter, never permission to restart this namespace.
            if (nextRevision != 0u && revision >= nextRevision)
                nextRevision = revision == uint.MaxValue ? 0u : revision + 1u;
        }

        // A resend samples a new pose, not a new coin. Use the existing
        // namespace clock so cuts, poses and the final terminal stay ordered.
        internal bool IssueGroundedPose(uint coinId, ref uint revision)
        {
            Record record;
            if (coinId == 0u || !records.TryGetValue(coinId, out record)
                || record.State != CoinTerminalState.Grounded || record.Revision != revision) return false;
            AdvanceRevision(CutRevision);
            if (!CanAllocateRevision()) return false;
            revision = nextRevision;
            AdvanceRevision(revision);
            record.Revision = revision;
            records[coinId] = record;
            return true;
        }

        // Only a live row can move forward. Admission of an unknown coin
        // still goes through MarkGrounded's normal capacity check.
        internal bool InstallGroundedPose(uint coinId, uint revision)
        {
            if (coinId == 0u || revision == 0u) return false;
            Record record;
            if (!records.TryGetValue(coinId, out record)) return MarkGrounded(coinId, revision);
            if (record.State != CoinTerminalState.Grounded || revision < record.Revision) return false;
            if (revision == record.Revision) return true;
            record.Revision = revision;
            records[coinId] = record;
            AdvanceRevision(revision);
            return true;
        }

        public bool MarkGrounded(uint coinId, uint revision)
        {
            Record record;
            if (records.TryGetValue(coinId, out record)) return record.Revision >= revision;
            if (AtCapacity) { CapacityHolds++; BaselineRequests++; return false; }
            Record created = new Record();
            created.CoinId = coinId;
            created.State = CoinTerminalState.Grounded;
            if (revision == 0u)
            {
                if (!CanAllocateRevision()) return false;
                created.Revision = nextRevision++;
            }
            else
            {
                // A revision handed in from outside still has to advance the
                // local counter, otherwise a later cut could not order records
                // taken from different sources.
                created.Revision = revision;
                AdvanceRevision(revision);
            }
            records[coinId] = created;
            order.Add(coinId);
            return true;
        }

        public bool TryPrepareBaseline(List<Record> terminals, HashSet<uint> liveIds,
            uint cutRevision, uint? frontier, out CoinTerminalLedger prepared)
        {
            prepared = null;
            if (terminals.Count > Capacity || liveIds.Count > Capacity
                || (frontier.HasValue && cutRevision > frontier.Value)) return false;
            CoinTerminalLedger candidate = new CoinTerminalLedger();
            candidate.InstallPreparedBaseline(this);
            Dictionary<uint, Record> received = new Dictionary<uint, Record>();
            foreach (Record incoming in terminals)
            {
                if (incoming.CoinId == 0u || incoming.Revision == 0u
                    || (incoming.State != CoinTerminalState.Grounded
                        && incoming.State != CoinTerminalState.Collected && incoming.State != CoinTerminalState.Expired)
                    || (frontier.HasValue && incoming.Revision > frontier.Value)) return false;
                Record prior;
                if (received.TryGetValue(incoming.CoinId, out prior))
                {
                    if (prior.State != incoming.State || prior.Revision != incoming.Revision) return false;
                    continue;
                }
                received.Add(incoming.CoinId, incoming);
                bool found = candidate.records.TryGetValue(incoming.CoinId, out prior);
                if (found && prior.State == CoinTerminalState.Grounded
                    && incoming.State != CoinTerminalState.Grounded && incoming.Revision <= prior.Revision) return false;
                if (found && prior.State != CoinTerminalState.Grounded)
                {
                    if (incoming.State == CoinTerminalState.Grounded) continue;
                    if (prior.State != incoming.State
                        || (prior.AuthoritativeTerminal && prior.Revision != incoming.Revision)) return false;
                }
                if (incoming.State == CoinTerminalState.Grounded && found)
                {
                    if (prior.Revision < incoming.Revision) return false;
                    continue;
                }
                Record installed = incoming;
                installed.AuthoritativeTerminal = incoming.State != CoinTerminalState.Grounded;
                if (found) installed.CommitSeq = prior.CommitSeq;
                if (incoming.State != CoinTerminalState.Grounded && (!found || prior.State == CoinTerminalState.Grounded))
                {
                    if (incoming.State == CoinTerminalState.Collected) candidate.CollectedCount++;
                    else candidate.ExpiredCount++;
                }
                candidate.records[incoming.CoinId] = installed;
                if (!found) candidate.order.Add(incoming.CoinId);
                candidate.AdvanceRevision(incoming.Revision);
            }
            uint cut = Math.Max(candidate.CutRevision, cutRevision);
            // Validate before reclaiming: a conflict hidden below the cut must not
            // authorize either wallet credit or deletion of the evidence it contradicts.
            for (int i = candidate.order.Count - 1; i >= 0; i--)
            {
                uint id = candidate.order[i];
                Record record = candidate.records[id];
                if (liveIds.Contains(id)) continue;
                bool obsolete = record.State == CoinTerminalState.Grounded
                    ? frontier.HasValue && record.Revision <= frontier.Value && record.Revision <= cut
                    : record.Revision <= cut;
                if (!obsolete) continue;
                candidate.records.Remove(id);
                candidate.order.RemoveAt(i);
            }
            if (candidate.Count > Capacity) return false;
            candidate.CutRevision = cut;
            candidate.AdvanceRevision(cut);
            prepared = candidate;
            return true;
        }

        public void InstallPreparedBaseline(CoinTerminalLedger prepared)
        {
            if (ReferenceEquals(this, prepared)) return;
            records.Clear();
            order.Clear();
            foreach (KeyValuePair<uint, Record> pair in prepared.records) records.Add(pair.Key, pair.Value);
            order.AddRange(prepared.order);
            nextRevision = prepared.nextRevision;
            CutRevision = prepared.CutRevision;
            ExpiredCount = prepared.ExpiredCount;
            CollectedCount = prepared.CollectedCount;
            DuplicateTerminals = prepared.DuplicateTerminals;
            CapacityHolds = prepared.CapacityHolds;
            BaselineRequests = prepared.BaselineRequests;
        }

        // Compaction is only legal behind a proven cut.
        public int CompactBehindCut(uint cutRevision)
        {
            if (cutRevision < CutRevision) return 0;
            CutRevision = cutRevision;
            int removed = 0;
            for (int i = order.Count - 1; i >= 0; i--)
            {
                Record record;
                if (!records.TryGetValue(order[i], out record)) { order.RemoveAt(i); continue; }
                if (record.Revision > cutRevision) continue;
                if (record.State == CoinTerminalState.Grounded) continue;
                records.Remove(record.CoinId);
                order.RemoveAt(i);
                removed++;
            }
            return removed;
        }

        public void Clear()
        {
            records.Clear();
            order.Clear();
            nextRevision = 1;
            CutRevision = 0;
        }

        public string Describe()
        {
            return "terminals=" + records.Count + " cut=" + CutRevision + " rev=" + nextRevision
                + " collected=" + CollectedCount + " expired=" + ExpiredCount
                + " dup=" + DuplicateTerminals + " holds=" + CapacityHolds;
        }
    }

    // The result of a claim, kept by the host so a duplicate claim id is
    // answered from the record instead of executing a second time (plan 6.4
    // rule 7).  The client's latch may only clear on an answer, and this is the
    // answer.
    public static class CoinClaimOutcome
    {
        public const byte None = 0;      // no result recorded yet
        public const byte Accepted = 1;  // income commit paid it
        public const byte Rejected = 2;  // host refused (no origin, no replica, ...)
        public const byte Expired = 3;   // the coin's window closed
        public const byte Duplicate = 4; // answered from the record
        // #239 R2: a rejection that is *final*.  `Rejected` stays retryable - the
        // claimant may simply be too far away this instant - while this value says
        // "this host has no such coin (any more)", which no retry can change.  The
        // claimant must retire its local copy instead of re-claiming.  Additive on
        // the wire: the outcome byte keeps its place and size, and a receiver that
        // does not know the value ignores the answer exactly as before (the
        // transaction stays open and retries).
        public const byte RejectedGone = 5;
        public const byte GoneCollected = 6;
        public const byte GoneExpired = 7;

        public static string Name(byte outcome)
        {
            switch (outcome)
            {
                case Accepted: return "Accepted";
                case Rejected: return "Rejected";
                case Expired: return "Expired";
                case Duplicate: return "Duplicate";
                case RejectedGone: return "RejectedGone";
                case GoneCollected: return "GoneCollected";
                case GoneExpired: return "GoneExpired";
                default: return "None";
            }
        }
    }

    public struct CoinClaimResult
    {
        public uint ClaimId;
        public uint CoinId;
        public byte Outcome;
        public uint ResultRevision;
        public long Amount;
        public ulong CommitSeq;
        public long CumulativeEarned;
        public ulong SourceEventId;
        public uint Ordinal;

        public bool IsTerminal { get { return Outcome != CoinClaimOutcome.None; } }

        public override string ToString()
        {
            return "claim=" + ClaimId + " coin=" + CoinId + " result=" + CoinClaimOutcome.Name(Outcome)
                + " rev=" + ResultRevision + " amount=" + Amount + " commit=" + CommitSeq
                + " src=" + SourceEventId + "#" + Ordinal;
        }
    }

    // Host side: the claim record.  First answer wins; a repeat of the same
    // claim id gets that first answer back; a repeat that names a different coin
    // is a conflict and is refused rather than answered.
    public sealed class CoinClaimRegistry
    {
        public const int Capacity = 1024;

        private readonly Dictionary<uint, CoinClaimResult> results =
            new Dictionary<uint, CoinClaimResult>();
        private readonly Dictionary<byte, Guid> incarnations = new Dictionary<byte, Guid>();
        private readonly List<uint> order = new List<uint>();
        public uint CutRevision;
        public long DuplicatesAnswered;
        public long Conflicts;
        public long CapacityHolds;
        public long BaselineRequests;

        public int Count { get { return results.Count; } }
        public bool AtCapacity { get { return results.Count >= Capacity; } }

        public void BindIncarnation(byte slot, Guid incarnation)
        {
            Guid previous;
            if (incarnations.TryGetValue(slot, out previous) && previous == incarnation) return;
            for (int index = order.Count - 1; index >= 0; index--)
            {
                uint claimId = order[index];
                if (CoinClaimIdNamespace.SlotOf(claimId) != slot) continue;
                results.Remove(claimId);
                order.RemoveAt(index);
            }
            incarnations[slot] = incarnation;
        }

        public bool TryGet(uint claimId, out CoinClaimResult result)
        {
            return results.TryGetValue(claimId, out result);
        }

        // Returns true when the result was newly recorded.  When the claim id is
        // already known, `answer` carries the first recorded result and the
        // duplicate is counted - the claim is not executed again.
        public bool RecordOrAnswer(CoinClaimResult incoming, out CoinClaimResult answer,
            out bool duplicate)
        {
            answer = new CoinClaimResult();
            duplicate = false;
            if (incoming.ClaimId == 0u || !incoming.IsTerminal) return false;
            CoinClaimResult existing;
            if (results.TryGetValue(incoming.ClaimId, out existing))
            {
                duplicate = true;
                answer = existing;
                if (existing.CoinId == incoming.CoinId) DuplicatesAnswered++;
                else Conflicts++;
                return false;
            }
            if (AtCapacity && !EvictBehindCut())
            {
                CapacityHolds++;
                BaselineRequests++;
                return false;
            }
            results[incoming.ClaimId] = incoming;
            order.Add(incoming.ClaimId);
            answer = incoming;
            return true;
        }

        // Only records behind a cut may be dropped: an older duplicate claim can
        // no longer arrive once the baseline proves the window is closed.
        public int CompactBehindCut(uint cutRevision)
        {
            if (cutRevision <= CutRevision) return 0;
            CutRevision = cutRevision;
            int removed = 0;
            for (int i = order.Count - 1; i >= 0; i--)
            {
                CoinClaimResult result;
                if (!results.TryGetValue(order[i], out result)) { order.RemoveAt(i); continue; }
                if (result.ResultRevision > cutRevision) continue;
                results.Remove(order[i]);
                order.RemoveAt(i);
                removed++;
            }
            return removed;
        }

        private bool EvictBehindCut()
        {
            if (CutRevision == 0u) return false;
            return CompactBehindCut(CutRevision) > 0;
        }

        public void Clear()
        {
            results.Clear();
            order.Clear();
            incarnations.Clear();
            CutRevision = 0u;
        }

        public string Describe()
        {
            return "claims=" + results.Count + " cut=" + CutRevision
                + " dup=" + DuplicatesAnswered + " conflicts=" + Conflicts
                + " holds=" + CapacityHolds;
        }
    }

    // P0-3: the claim-id namespace is a pure function of (slot, counter) and it lives
    // here - next to the transaction it protects, and inside the source set the R3
    // contract gate links - so an offline fixture can assert the property that matters
    // without a host, a socket or a live coin: **two slots can never mint the same id**.
    // `EtgMultiplayerCurrency.NextCoinClaimId` composes through this type instead of
    // open-coding the shift, so the fixture and the product cannot drift apart.
    public static class CoinClaimIdNamespace
    {
        public const int SlotShift = 24;
        public const uint CounterMask = (1u << SlotShift) - 1u;

        // 0 is not a valid claim id (the wire treats it as "none"), so a zero counter
        // is remapped exactly as the caller used to do inline.
        public static uint Compose(byte slot, uint counter)
        {
            if (counter == 0u) counter = 1u;
            return ((uint)slot << SlotShift) | (counter & CounterMask);
        }

        public static byte SlotOf(uint claimId) { return (byte)(claimId >> SlotShift); }

        public static uint CounterOf(uint claimId) { return claimId & CounterMask; }
    }

    // Client side: the latch that keeps a native coin from being picked up twice
    // while its claim transaction is still open.
    public sealed class CoinClaimTransaction
    {
        public const byte Open = 0;
        public const byte ReceiptReceived = 1;
        public const byte Collected = 2;
        public const byte Rejected = 3;
        public const byte Expired = 4;
        // P0-3: a terminal state for an answer whose coin does not match this
        // transaction.  With slot-prefixed claim ids this can no longer happen between
        // well-behaved participants, but the transaction must still end rather than
        // retry forever if it ever does (that was the pre-fix behaviour).
        public const byte Mismatched = 5;
        // #239 R2: the host answered "the coin is gone" (final).  The caller stops
        // claiming this coin and retires the local replica in
        // `ReleaseRejectedCoinClaim`; the state exists so that transition cannot be
        // confused with a retryable rejection.
        public const byte Gone = 6;

        public uint ClaimId;
        public uint CoinId;
        public byte State;
        public uint ResultRevision;
        public byte TerminalState;
        public float FirstSentAt;
        public float NextRetryAt;
        public int Attempts;
        public float OriginalReceivedAt;
        public bool Latched;
        // Set once when the fast attempt budget is exhausted, so "starved" counts
        // claims in that state rather than every slow retry of one claim.
        public bool Starved;

        public bool IsOpen { get { return State == Open; } }
        public bool IsResolved { get { return State != Open; } }

        // Bounded retry until a receipt arrives.  Exhausting the attempts is a
        // visible state, not a silent one: the coin stays latched (the native
        // pickup must not mint locally) and the caller reports recovery required.
        public bool TryScheduleRetry(float now, float interval, int maxAttempts)
        {
            if (State != Open) return false;
            if (Attempts >= maxAttempts)
            {
                State = Expired;
                return false;
            }
            Attempts++;
            NextRetryAt = now + interval;
            return true;
        }

        // Apply the host's answer.  A duplicate answer is the receipt the first
        // attempt was missing, so the latch clears exactly like a first answer.
        //
        // P0-3: the mismatch transition lives **here**, in the state machine, not in
        // the I/O layer (`EtgMultiplayerCurrency`) that used to set `State` itself.
        // Two reasons: (a) "this transaction can never be satisfied" is a property of
        // the transaction, and (b) a pure-logic fixture can then observe it without a
        // host, a socket or a live coin - which is exactly what the P0-3 leftover asks
        // for.  An answer naming a *different coin* is terminal (the old code retried
        // it forever, 472 repeats of one colliding pair); an answer naming a different
        // *claim id* is simply not this transaction's answer and must leave it alone.
        public bool ApplyResult(CoinClaimResult result)
        {
            if (result.ClaimId != ClaimId) return false;
            if (result.Outcome != CoinClaimOutcome.Accepted && result.Outcome != CoinClaimOutcome.Rejected
                && result.Outcome != CoinClaimOutcome.Expired && result.Outcome != CoinClaimOutcome.Duplicate
                && result.Outcome != CoinClaimOutcome.RejectedGone
                && result.Outcome != CoinClaimOutcome.GoneCollected && result.Outcome != CoinClaimOutcome.GoneExpired)
                return false;
            if ((result.Outcome == CoinClaimOutcome.GoneCollected || result.Outcome == CoinClaimOutcome.GoneExpired)
                && result.ResultRevision == 0u) return false;
            if (result.Outcome == CoinClaimOutcome.Duplicate && result.CommitSeq == 0UL) return false;
            if (result.CoinId != CoinId)
            {
                State = Mismatched;
                Latched = false;
                return false;
            }
            ResultRevision = result.ResultRevision;
            if (result.Outcome == CoinClaimOutcome.Accepted || result.Outcome == CoinClaimOutcome.Duplicate)
            {
                State = Collected;
                Latched = false;
                return true;
            }
            if (result.Outcome == CoinClaimOutcome.Rejected)
            {
                State = Rejected;
                Latched = false;
                return true;
            }
            if (result.Outcome == CoinClaimOutcome.Expired)
            {
                // The window closed without a decision: keep the latch, the
                // caller must go through recovery rather than mint locally.
                State = Expired;
                return true;
            }
            if (result.Outcome == CoinClaimOutcome.RejectedGone
                || result.Outcome == CoinClaimOutcome.GoneCollected || result.Outcome == CoinClaimOutcome.GoneExpired)
            {
                // A retained host terminal keeps its real state and revision. Gone
                // without a retained record retires the display, not the income ledger.
                TerminalState = result.Outcome == CoinClaimOutcome.GoneCollected ? CoinTerminalState.Collected
                    : result.Outcome == CoinClaimOutcome.GoneExpired ? CoinTerminalState.Expired : (byte)0;
                State = Gone;
                Latched = false;
                return true;
            }
            return false;
        }

        public string Describe()
        {
            return "claim=" + ClaimId + " coin=" + CoinId + " state=" + State
                + " attempts=" + Attempts + " latched=" + Latched;
        }
    }
}
