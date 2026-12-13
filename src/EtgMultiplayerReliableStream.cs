using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // R2 reliable transactions (plan 5.3).  The bug this replaces is subtle and
    // was measured: the old TransactionLedger answered "is this new?" by
    // comparing against the *highest* transaction it had ever seen, so a
    // transaction that was never seen but carries a lower number was rejected
    // as stale and disappeared (P1-07), and a business id re-sent under a new
    // delivery number could execute twice.
    //
    // The contract here separates the two:
    //   * business identity: (Branch, origin incarnation, domain, txnId) - the
    //     thing that must execute at most once, forever, per namespace;
    //   * delivery sequence: a per-receiver ulong handed out only when a
    //     message actually enters that receiver's outbox, so filtering or
    //     targeted sends cannot punch unrecoverable holes.
    // Offline on purpose: this file is compiled into both the plugin and the
    // contract suite.

    public static class TransactionDomains
    {
        public const byte Blank = 1;
        public const byte Environment = 2;
        public const byte PickupGrant = 3;
        // W-1（Revision 65 批次）：死亡描述符的可靠流——每层一条 host→all 编号流，
        // 接收端按前缀提交、空洞整包挂起；客户端回 0xA4 报本层 terminal 水位。
        public const byte Death = 4;
        public const byte ProjectileReflection = 5;
    }

    public struct TransactionKey : IEquatable<TransactionKey>
    {
        public Guid BranchId;
        public Guid OriginIncarnation;
        public byte Domain;
        public ulong TxnId;

        public TransactionKey(Guid branchId, Guid originIncarnation, byte domain, ulong txnId)
        {
            BranchId = branchId;
            OriginIncarnation = originIncarnation;
            Domain = domain;
            TxnId = txnId;
        }

        public bool IsValid
        {
            get { return OriginIncarnation != Guid.Empty && Domain != 0 && TxnId != 0UL; }
        }

        public bool Equals(TransactionKey other)
        {
            return BranchId.Equals(other.BranchId) && OriginIncarnation.Equals(other.OriginIncarnation)
                && Domain == other.Domain && TxnId == other.TxnId;
        }

        public override bool Equals(object obj) { return obj is TransactionKey && Equals((TransactionKey)obj); }

        public override int GetHashCode()
        {
            int hash = BranchId.GetHashCode();
            hash = (hash * 397) ^ OriginIncarnation.GetHashCode();
            hash = (hash * 397) ^ (int)Domain;
            hash = (hash * 397) ^ TxnId.GetHashCode();
            return hash;
        }

        public override string ToString()
        {
            return "b" + WireSessionKey.ShortId(BranchId) + "/i" + WireSessionKey.ShortId(OriginIncarnation)
                + "/d" + Domain + "/t" + TxnId.ToString();
        }
    }

    public static class TxnState
    {
        public const byte Unknown = 0;
        public const byte Pending = 1;
        public const byte Accepted = 2;
        public const byte Executing = 3;
        public const byte Executed = 4;
        public const byte Aborted = 5;
        public const byte Indeterminate = 6;

        public static bool IsTerminal(byte state) { return state == Executed || state == Aborted; }
        public static string Name(byte state)
        {
            switch (state)
            {
                case Pending: return "Pending";
                case Accepted: return "Accepted";
                case Executing: return "Executing";
                case Executed: return "Executed";
                case Aborted: return "Aborted";
                case Indeterminate: return "Indeterminate";
                default: return "Unknown";
            }
        }
    }

    public static class ReceiveOutcome
    {
        public const byte RejectInvalid = 0;
        public const byte ProtocolError = 1;
        public const byte Duplicate = 2;
        public const byte CoveredNeedsBaseline = 3;
        public const byte AcceptedInOrder = 4;
        public const byte AcceptedOutOfOrder = 5;
        public const byte NeedBaseline = 6;
        public const byte Busy = 7;

        public static string Name(byte outcome)
        {
            switch (outcome)
            {
                case ProtocolError: return "ProtocolError";
                case Duplicate: return "Duplicate";
                case CoveredNeedsBaseline: return "CoveredNeedsBaseline";
                case AcceptedInOrder: return "AcceptedInOrder";
                case AcceptedOutOfOrder: return "AcceptedOutOfOrder";
                case NeedBaseline: return "NeedBaseline";
                case Busy: return "Busy";
                default: return "RejectInvalid";
            }
        }
    }

    public struct TransactionReceiveResult
    {
        public byte Outcome;
        public byte State;      // state of the stored record for Duplicate
        public ulong Seq;
        public string Reason;
    }

    // One causal stream for one receiver (plan 5.3): nextToCommit, terminated
    // contiguous prefix, fixed gap window, recent result cache and the
    // per-business-id admission record.
    public sealed class ReliableTransactionReceiver
    {
        public const int GapWindow = 256;
        public const int RecentResults = 256;
        public const int MaxTracked = 512;

        private struct Slot
        {
            public byte State;
            public uint PayloadHash;
            public TransactionKey Key;
            public float ReceivedAt;
        }

        private struct KeyRecord
        {
            public byte State;
            public uint PayloadHash;
            public ulong Seq;
            public uint ResultHash;
        }

        private readonly Dictionary<ulong, Slot> slots = new Dictionary<ulong, Slot>();
        private readonly Dictionary<ulong, Slot> decided = new Dictionary<ulong, Slot>();
        private readonly Dictionary<ulong, uint> decidedResult = new Dictionary<ulong, uint>();
        private readonly Queue<ulong> decidedOrder = new Queue<ulong>();
        private readonly List<TransactionKey> compact = new List<TransactionKey>();
        private readonly Dictionary<TransactionKey, KeyRecord> byKey = new Dictionary<TransactionKey, KeyRecord>();
        private ulong terminalPrefix = 1UL;

        // The stream's base is the first delivery sequence the sender may use in
        // this namespace.  It is explicit (not "whatever arrived first") so an
        // out-of-order delivery cannot redefine where the stream starts - that
        // is what let the frozen ledger lose transaction 1 behind transaction 2.
        public void SetBase(ulong baseSequence)
        {
            if (baseSequence == 0UL) baseSequence = 1UL;
            terminalPrefix = baseSequence;
        }

        public ulong BaseSequence { get { return terminalPrefix; } }

        public ulong TerminalPrefix { get { return terminalPrefix; } }

        // A sender-provided baseline is only safe before any admission.
        public bool IsFresh
        {
            get
            {
                return TerminalPrefix == 1UL && slots.Count == 0 && byKey.Count == 0
                    && decidedOrder.Count == 0 && AcceptedCount == 0L;
            }
        }
        public ulong NextToCommit { get { return terminalPrefix; } }
        public int TrackedCount { get { return slots.Count; } }
        public int BusinessRecordCount { get { return byKey.Count; } }
        public int RecentResultCount { get { return decidedOrder.Count; } }

        public long AcceptedCount;
        public long DuplicateCount;
        public long StaleCoveredCount;
        public long ProtocolErrorCount;
        public long BusyCount;
        public long NeedBaselineCount;
        public long GapReorders;
        public long ExecutedCount;
        public long AbortedCount;
        public long IndeterminateCount;
        public long CompactedRecords;

        public void Clear()
        {
            slots.Clear();
            decided.Clear();
            decidedResult.Clear();
            decidedOrder.Clear();
            byKey.Clear();
            terminalPrefix = 1UL;
        }

        public byte StateOfSequence(ulong seq)
        {
            Slot slot;
            if (slots.TryGetValue(seq, out slot)) return slot.State;
            if (decided.TryGetValue(seq, out slot)) return slot.State;
            return TxnState.Unknown;
        }

        public bool TryGetBusinessState(TransactionKey key, out byte state)
        {
            KeyRecord record;
            if (byKey.TryGetValue(key, out record)) { state = record.State; return true; }
            state = TxnState.Unknown;
            return false;
        }

        // The receive contract.  `receivedAt` is the original arrival time and
        // is preserved through gap storage so latency accounting is not reset
        // by a reorder.
        public TransactionReceiveResult Receive(ulong seq, TransactionKey key, uint payloadHash, float receivedAt,
            bool canAdmit = true)
        {
            TransactionReceiveResult result = new TransactionReceiveResult();
            result.Seq = seq;
            result.State = TxnState.Unknown;
            result.Reason = "";
            if (seq == 0UL || payloadHash == 0u || !key.IsValid)
            {
                result.Outcome = ReceiveOutcome.RejectInvalid;
                result.Reason = "malformed";
                return result;
            }
            if (seq < terminalPrefix)
            {
                // 1) Already covered by the terminated contiguous prefix: answer
                //    from the retained result if we still have it, otherwise demand
                //    a baseline.  Never re-execute.
                Slot decidedSlot;
                if (decided.TryGetValue(seq, out decidedSlot) && decidedSlot.Key.IsValid)
                {
                    if (!decidedSlot.Key.Equals(key) || decidedSlot.PayloadHash != payloadHash)
                    {
                        result.Outcome = ReceiveOutcome.ProtocolError;
                        result.Reason = "same-terminal-seq-different-request";
                        ProtocolErrorCount++;
                        return result;
                    }
                    result.Outcome = ReceiveOutcome.Duplicate;
                    result.State = decidedSlot.State;
                    result.Reason = "covered-terminal-prefix";
                    DuplicateCount++;
                    return result;
                }
                result.Outcome = ReceiveOutcome.CoveredNeedsBaseline;
                result.Reason = "covered-request-identity-unavailable";
                StaleCoveredCount++;
                return result;
            }
            // An occupied sequence owns its complete request identity. Check it
            // before the business index, which may point at a different slot.
            Slot existing;
            if (slots.TryGetValue(seq, out existing))
            {
                if (!existing.Key.Equals(key) || existing.PayloadHash != payloadHash)
                {
                    result.Outcome = ReceiveOutcome.ProtocolError;
                    result.State = existing.State;
                    result.Reason = "same-seq-different-request";
                    ProtocolErrorCount++;
                    return result;
                }
                result.Outcome = ReceiveOutcome.Duplicate;
                result.State = existing.State;
                result.Reason = "retransmit";
                DuplicateCount++;
                return result;
            }
            // Business de-duplication, independent of the delivery sequence.
            //    The same business id under a new delivery number must not run
            //    again, and it must not stall the prefix waiting for that new
            //    number either.
            KeyRecord known;
            if (byKey.TryGetValue(key, out known))
            {
                if (known.PayloadHash != payloadHash)
                {
                    result.Outcome = ReceiveOutcome.ProtocolError;
                    result.State = known.State;
                    result.Reason = "same-txn-different-payload";
                    ProtocolErrorCount++;
                    return result;
                }
                result.Outcome = ReceiveOutcome.Duplicate;
                result.State = known.State;
                result.Seq = known.Seq;
                result.Reason = known.Seq == seq ? "retransmit" : "same-txn-new-delivery-seq";
                DuplicateCount++;
                return result;
            }
            // 4) Window and capacity bounds: refuse without admitting, so a
            //    retry is never poisoned by a refusal.
            // MaxValue has no representable successor; rotate the namespace
            // before admitting it. Subtraction is safe after the prefix check.
            if (seq == ulong.MaxValue || seq - terminalPrefix >= (ulong)GapWindow)
            {
                result.Outcome = ReceiveOutcome.NeedBaseline;
                result.Reason = "beyond-gap-window";
                NeedBaselineCount++;
                return result;
            }
            if (!canAdmit || slots.Count >= MaxTracked)
            {
                result.Outcome = ReceiveOutcome.Busy;
                result.Reason = canAdmit ? "tracked-capacity" : "caller-capacity";
                BusyCount++;
                return result;
            }
            Slot slot = new Slot();
            slot.State = TxnState.Accepted;
            slot.PayloadHash = payloadHash;
            slot.Key = key;
            slot.ReceivedAt = receivedAt;
            slots[seq] = slot;
            KeyRecord record = new KeyRecord();
            record.State = TxnState.Accepted;
            record.PayloadHash = payloadHash;
            record.Seq = seq;
            byKey[key] = record;
            AcceptedCount++;
            bool inOrder = seq == terminalPrefix;
            if (inOrder)
            {
                result.Outcome = ReceiveOutcome.AcceptedInOrder;
                result.State = TxnState.Accepted;
            }
            else
            {
                result.Outcome = ReceiveOutcome.AcceptedOutOfOrder;
                result.State = TxnState.Accepted;
                if (seq > terminalPrefix) GapReorders++;
            }
            return result;
        }

        // A full reorder queue cannot admit its missing head. Keep one free
        // until that head arrives; duplicate checks still run before capacity.
        public bool CanAdmitWithHeadroom(ulong seq, int available)
        {
            return available > 0 && (available > 1 || seq == terminalPrefix || slots.ContainsKey(terminalPrefix));
        }

        public float OldestTrackedAt
        {
            get
            {
                float oldest = float.MaxValue;
                foreach (KeyValuePair<ulong, Slot> pair in slots)
                    if (pair.Value.ReceivedAt < oldest) oldest = pair.Value.ReceivedAt;
                return oldest;
            }
        }

        // An admitted successor is evidence of a hole in THIS stream. Its
        // arrival time survives retries and time spent waiting for other heads.
        // Only cross holes witnessed for a full grace period. A present head
        // (including an executing or indeterminate one) is never skipped.
        public int RecoverMissingHeads(float now, float grace, uint resultHash)
        {
            if (slots.Count == 0 || slots.ContainsKey(terminalPrefix)) return 0;
            ulong witness = 0;
            foreach (KeyValuePair<ulong, Slot> pair in slots)
                if (pair.Key > witness && now - pair.Value.ReceivedAt >= grace) witness = pair.Key;
            int count = 0;
            while (count < GapWindow && terminalPrefix < witness && AbandonMissingHead(terminalPrefix, resultHash))
                count++;
            return count;
        }

        // The head of the causal stream, ready to execute.  The caller applies
        // the native effect and then calls Commit/Abort/MarkIndeterminate.
        public bool TryDequeueReady(out ulong seq, out TransactionKey key)
        {
            seq = 0UL;
            key = new TransactionKey();
            Slot slot;
            if (!slots.TryGetValue(terminalPrefix, out slot)) return false;
            if (slot.State != TxnState.Accepted) return false;
            seq = terminalPrefix;
            key = slot.Key;
            return true;
        }

        // A broadcast stream can lose a sequence for good (the sender's retry
        // window closed before the receiver could fill the hole).  The hole is
        // recorded as a decided non-execution with an explicit reason, which is
        // what lets the contiguous prefix advance; it is never reported as an
        // execution and never re-run.
        public bool AbandonMissingHead(ulong seq, uint resultHash)
        {
            if (seq == ulong.MaxValue) return false;
            if (seq != terminalPrefix) return false;
            if (slots.ContainsKey(seq)) return false;
            // No request was admitted for this hole, so it cannot answer a
            // later request with an identity-bound duplicate result.
            RememberDecision(seq, new Slot { State = TxnState.Aborted }, resultHash);
            MissingHeadAbandons++;
            AbortedCount++;
            // The hole is decided, so the prefix moves past it.  Advance() alone
            // cannot do that: it stops at the first sequence with no stored slot,
            // which is exactly this one.
            terminalPrefix = seq + 1UL;
            Advance();
            return true;
        }

        public long MissingHeadAbandons;

        public void MarkExecuting(ulong seq)
        {
            UpdateSlot(seq, TxnState.Executing, 0u, false);
        }

        public void Commit(ulong seq, uint resultHash)
        {
            if (!UpdateSlot(seq, TxnState.Executed, resultHash, true)) return;
            ExecutedCount++;
            Advance();
        }

        public void Abort(ulong seq, uint resultHash)
        {
            if (!UpdateSlot(seq, TxnState.Aborted, resultHash, true)) return;
            AbortedCount++;
            Advance();
        }

        // A native call threw after it may already have had a partial effect:
        // the transaction is neither committed nor safely re-runnable, so it
        // stays non-terminal and the caller enters controlled recovery.
        public void MarkIndeterminate(ulong seq)
        {
            if (!UpdateSlot(seq, TxnState.Indeterminate, 0u, false)) return;
            IndeterminateCount++;
        }

        // A caller which has arranged recovery by authoritative state (not
        // replay) may retire an uncertain head. Preserve its distinct outcome
        // in the duplicate cache; do not invent a successful commit or abort.
        public bool RetireIndeterminateHead(ulong seq, uint resultHash)
        {
            Slot slot;
            if (seq != terminalPrefix || !slots.TryGetValue(seq, out slot)
                || slot.State != TxnState.Indeterminate) return false;
            RememberDecision(seq, slot, resultHash);
            slots.Remove(seq);
            byKey.Remove(slot.Key);
            CompactedRecords++;
            terminalPrefix++;
            Advance();
            return true;
        }

        public bool HasIndeterminate
        {
            get
            {
                foreach (KeyValuePair<ulong, Slot> pair in slots)
                    if (pair.Value.State == TxnState.Indeterminate) return true;
                return false;
            }
        }

        private bool UpdateSlot(ulong seq, byte state, uint resultHash, bool terminal)
        {
            Slot slot;
            if (!slots.TryGetValue(seq, out slot)) return false;
            byte previous = slot.State;
            // Out-of-order terminals can remain in slots behind a gap. Their
            // state, result and cache position are immutable even there.
            if (TxnState.IsTerminal(previous) || previous == state
                || (previous == TxnState.Indeterminate && state == TxnState.Executing)) return false;
            slot.State = state;
            slots[seq] = slot;
            KeyRecord record;
            if (byKey.TryGetValue(slot.Key, out record) && record.Seq == seq)
            {
                record.State = state;
                record.ResultHash = resultHash;
                byKey[slot.Key] = record;
            }
            if (terminal) RememberDecision(seq, slot, resultHash);
            return previous != TxnState.Unknown;
        }

        private void RememberDecision(ulong seq, Slot slot, uint resultHash)
        {
            decided[seq] = slot;
            decidedResult[seq] = resultHash;
            decidedOrder.Enqueue(seq);
            if (decidedOrder.Count > RecentResults)
            {
                ulong oldest = decidedOrder.Dequeue();
                decided.Remove(oldest);
                decidedResult.Remove(oldest);
            }
        }

        // Advance the terminated contiguous prefix and compact the business
        // records that the prefix now covers.  Compaction is only allowed with
        // that coverage proof - an Accepted/Executing record is never dropped.
        private void Advance()
        {
            while (true)
            {
                Slot slot;
                if (!slots.TryGetValue(terminalPrefix, out slot)) break;
                if (!TxnState.IsTerminal(slot.State)) break;
                slots.Remove(terminalPrefix);
                terminalPrefix++;
            }
            foreach (KeyValuePair<TransactionKey, KeyRecord> pair in byKey)
            {
                if (!TxnState.IsTerminal(pair.Value.State) || pair.Value.Seq >= terminalPrefix) continue;
                compact.Add(pair.Key);
            }
            for (int i = 0; i < compact.Count; i++) byKey.Remove(compact[i]);
            CompactedRecords += compact.Count;
            compact.Clear();
        }

        public uint ResultHashOf(ulong seq)
        {
            uint hash;
            return decidedResult.TryGetValue(seq, out hash) ? hash : 0u;
        }

        public string Describe()
        {
            return "prefix=" + terminalPrefix + " tracked=" + slots.Count + " business=" + byKey.Count
                + " accepted=" + AcceptedCount + " dup=" + DuplicateCount + " coveredStale=" + StaleCoveredCount
                + " protoErr=" + ProtocolErrorCount + " busy=" + BusyCount + " needBaseline=" + NeedBaselineCount
                + " reorders=" + GapReorders + " executed=" + ExecutedCount + " aborted=" + AbortedCount
                + " indeterminate=" + IndeterminateCount + " compacted=" + CompactedRecords;
        }
    }

    // Sender side of the same contract: the delivery sequence is allocated when
    // the transaction enters THIS receiver's outbox, a retransmission always
    // reuses the original number, and an entry leaves the outbox only when the
    // receiver reports a terminal state.
    public sealed class ReliableTransactionSender
    {
        private const int MaxRetryBackoffShift = 5;

        private struct Outgoing
        {
            public ulong Seq;
            public TransactionKey Key;
            public uint PayloadHash;
            public byte State;
            public float LastScheduledAt;
            public int RetryBackoffShift;
            public int Sends;
            // P2-7 (H6): the receiver acknowledged a NON-terminal state (Accepted/Executing).
            // That means it has the request and is working on it - re-sending it just gets a
            // `Duplicate` (the receiver answers Accepted slots with Duplicate) which maps back
            // to a non-terminal state while the receiver is still working. An accepted
            // entry therefore stops being a retransmit candidate; it stays in the outbox only
            // so a later terminal ACK can still release it.
            public bool Accepted;
        }

        private readonly List<Outgoing> outbox = new List<Outgoing>();
        private readonly Dictionary<TransactionKey, ulong> seqByKey = new Dictionary<TransactionKey, ulong>();
        private ulong nextSeq = 1UL;

        public int OutboxCount { get { return outbox.Count; } }
        public ulong NextDeliverySeq { get { return nextSeq; } }

        public long EnqueuedCount;
        public long RetransmitCount;
        public long AckedCount;
        // P2-8 (H7): re-enqueues that replaced a dangling key->seq mapping whose entry had
        // already left the outbox.  Non-zero means a business id came back after its
        // terminal and was correctly given a fresh sequence instead of a dead one.
        public long StaleKeyReenqueues;

        public void Clear()
        {
            outbox.Clear();
            seqByKey.Clear();
            nextSeq = 1UL;
        }

        // Returns the delivery sequence.  Re-enqueueing the same business id
        // returns the ORIGINAL sequence: a reconnect must not hand an old
        // business id a new number and then re-run it.
        public ulong Enqueue(TransactionKey key, uint payloadHash, float now)
        {
            ulong existing;
            if (seqByKey.TryGetValue(key, out existing))
            {
                for (int i = 0; i < outbox.Count; i++)
                    if (outbox[i].Seq == existing)
                    {
                        Outgoing again = outbox[i];
                        if (again.PayloadHash != payloadHash) { again.PayloadHash = payloadHash; }
                        outbox[i] = again;
                        return existing;
                    }
                // P2-8 (H7): the key still maps to a sequence that is no longer in the
                // outbox - the entry was removed when a terminal ACK arrived, but seqByKey
                // was not (or a later path left a dangling mapping).  Returning `existing`
                // handed the caller a sequence that belongs to no outbox entry, so its ACK
                // and retransmit could never find it and the business result was silently
                // lost.  Clear the stale mapping and fall through to enqueue a fresh one.
                seqByKey.Remove(key);
                StaleKeyReenqueues++;
            }
            if (nextSeq == 0UL)
            {
                // The ulong space is not allowed to wrap: the caller must open a
                // new namespace (new branch/incarnation) instead.
                throw new InvalidOperationException("delivery sequence space exhausted; open a new namespace");
            }
            Outgoing entry = new Outgoing();
            entry.Seq = nextSeq;
            entry.Key = key;
            entry.PayloadHash = payloadHash;
            entry.State = TxnState.Pending;
            entry.LastScheduledAt = now;
            entry.Sends = 0;
            outbox.Add(entry);
            seqByKey[key] = nextSeq;
            nextSeq++;
            EnqueuedCount++;
            return entry.Seq;
        }

        public int RetransmitsDue(float now, float timeoutSeconds, ulong[] outSeqs, int max)
        {
            int count = 0;
            int limit = Math.Min(max, outSeqs.Length);
            for (int i = 0; i < outbox.Count && count < limit; i++)
            {
                Outgoing entry = outbox[i];
                // P2-7 (H6): an accepted-but-not-terminal entry is not a retransmit
                // candidate - the peer already has it.
                if (entry.Accepted) continue;
                float interval = timeoutSeconds * (1 << entry.RetryBackoffShift);
                if (now - entry.LastScheduledAt < interval) continue;
                outSeqs[count++] = entry.Seq;
                entry.LastScheduledAt = now;
                if (entry.RetryBackoffShift < MaxRetryBackoffShift) entry.RetryBackoffShift++;
                outbox[i] = entry;
            }
            return count;
        }

        public void MarkSent(ulong seq)
        {
            for (int i = 0; i < outbox.Count; i++)
                if (outbox[i].Seq == seq)
                {
                    Outgoing entry = outbox[i];
                    if (entry.Sends > 0) RetransmitCount++;
                    entry.Sends++;
                    outbox[i] = entry;
                    return;
                }
        }

        // Accepted keeps the Outbox entry (the sender still owes/awaits the
        // business result); only a terminal state releases it.
        public void Acknowledge(ulong seq, byte state)
        {
            for (int i = 0; i < outbox.Count; i++)
            {
                if (outbox[i].Seq != seq) continue;
                Outgoing entry = outbox[i];
                entry.State = state;
                if (TxnState.IsTerminal(state))
                {
                    outbox.RemoveAt(i);
                    seqByKey.Remove(entry.Key);
                    AckedCount++;
                }
                else
                {
                    // P2-7 (H6): mark accepted so RetransmitsDue stops re-sending it.  The
                    // entry stays in the outbox until the terminal ACK arrives, so the
                    // business result is still tracked and the key is not handed out again.
                    entry.Accepted = true;
                    outbox[i] = entry;
                }
                return;
            }
        }

        public bool Contains(TransactionKey key)
        {
            return seqByKey.ContainsKey(key);
        }
    }
}
