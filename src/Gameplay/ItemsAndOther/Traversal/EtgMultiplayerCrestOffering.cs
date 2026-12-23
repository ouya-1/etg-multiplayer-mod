using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class CrestOfferingCoordinator
    {
        // The host adds the native door binding; transaction policy needs only these values.
        internal abstract class Transaction
        {
            public CrestOfferingFrame frame;
            public readonly Dictionary<Guid, int> members = new Dictionary<Guid, int>();
            public readonly HashSet<Guid> acknowledged = new HashSet<Guid>();
            public bool queued, prepared, committed, cancelled, pendingRequest, localApplied, localPersisted;
            public float expiresAt, retryAt;
        }

        internal abstract class RecoverySnapshot
        {
            public readonly Dictionary<Guid, int> items = new Dictionary<Guid, int>();
            public readonly List<CrestOfferingFrame> transactions = new List<CrestOfferingFrame>();

            internal void Validate<T>(List<T> passives, Func<T, int> pickupId, Guid owner, uint epoch, int floor)
            {
                CrestRecoveryJournal.Validate(items, transactions, passives, pickupId, owner, epoch, floor);
            }
        }

        internal enum ClientStep { Ignore, Drop, Prepare, Apply, Reject }
        internal enum HostStep { Ignore, Enqueue, ReplyCommit, ReplyReject, RejectQuery, TryCommit, Reject }
        internal enum CommitStep { Wait, Reject, Persist }

        internal static ClientStep ClientCommand(CrestOfferingFrame frame, Transaction transaction, Guid owner, int floor)
        {
            switch (frame.command)
            {
                case CrestOfferingCommand.Prepare:
                    if (frame.floor != floor) return ClientStep.Drop;
                    if (transaction == null || (!transaction.committed && !transaction.cancelled)) return ClientStep.Prepare;
                    break;
                case CrestOfferingCommand.Commit:
                    if (frame.offerings.ContainsKey(owner)) return ClientStep.Apply;
                    break;
                case CrestOfferingCommand.Reject:
                    if (transaction != null && !transaction.committed) return ClientStep.Reject;
                    break;
            }
            return ClientStep.Ignore;
        }

        internal static void AcceptCommit(Transaction transaction, CrestOfferingFrame frame)
        {
            transaction.frame = frame;
            transaction.committed = true;
            transaction.cancelled = false;
            transaction.pendingRequest = false;
        }

        internal static HostStep HostCommand(CrestOfferingFrame frame, Transaction transaction, Guid peer)
        {
            switch (frame.command)
            {
                case CrestOfferingCommand.Request:
                    if (frame.requester != peer) break;
                    if (transaction == null) return HostStep.Enqueue;
                    if (transaction.committed) return HostStep.ReplyCommit;
                    if (transaction.cancelled) return HostStep.ReplyReject;
                    break;
                case CrestOfferingCommand.Query:
                    if (transaction != null && transaction.committed && transaction.frame.offerings.ContainsKey(peer))
                        return HostStep.ReplyCommit;
                    if (transaction == null || transaction.cancelled) return HostStep.RejectQuery;
                    break;
                case CrestOfferingCommand.Offer:
                    if (transaction == null || transaction.committed || transaction.cancelled
                        || !transaction.members.ContainsKey(peer)) break;
                    if (!transaction.frame.offerings.ContainsKey(peer)) transaction.frame.offerings.Add(peer, frame.token);
                    return HostStep.TryCommit;
                case CrestOfferingCommand.Ack:
                    if (transaction != null && transaction.committed && transaction.frame.offerings.ContainsKey(peer))
                        transaction.acknowledged.Add(peer);
                    break;
                case CrestOfferingCommand.Cancel:
                    if (transaction != null && frame.requester == peer)
                        return transaction.committed ? HostStep.ReplyCommit : HostStep.Reject;
                    break;
            }
            return HostStep.Ignore;
        }

        internal static bool CanBegin<T>(Transaction transaction, CrestOfferingFrame frame, Dictionary<Guid, T> transactions,
            float now, int floor) where T : Transaction
        {
            if (transaction.cancelled || now >= transaction.expiresAt || frame.floor != floor) return false;
            foreach (T previous in transactions.Values)
                if (previous != transaction && previous.committed && previous.frame.floor == frame.floor
                    && previous.frame.door == frame.door) return false;
            return true;
        }

        internal static CommitStep BeginCommit(Transaction transaction, float now, int floor)
        {
            if (transaction.committed || transaction.cancelled || transaction.queued) return CommitStep.Wait;
            if (now >= transaction.expiresAt || transaction.frame.floor != floor) return CommitStep.Reject;
            if (!transaction.prepared || transaction.frame.offerings.Count != transaction.members.Count) return CommitStep.Wait;
            if (transaction.frame.offerings[transaction.frame.requester] != transaction.frame.token) return CommitStep.Reject;
            // Persistence must see the committed decision. The host rolls it back on a failed write.
            transaction.committed = true;
            return CommitStep.Persist;
        }

        internal static bool Reject(Transaction transaction)
        {
            if (transaction.committed) return false;
            transaction.cancelled = true;
            transaction.pendingRequest = false;
            return true;
        }

        internal static void CaptureTransactions<T>(RecoverySnapshot snapshot, Dictionary<Guid, T> transactions, Guid owner)
            where T : Transaction
        {
            foreach (T transaction in transactions.Values)
                if (!transaction.cancelled && (transaction.committed || transaction.frame.offerings.ContainsKey(owner)))
                    snapshot.transactions.Add(CrestOfferingWire.Copy(transaction.frame,
                        transaction.committed ? CrestOfferingCommand.Commit : CrestOfferingCommand.Prepare));
        }

        internal static void RestoreTransactions<T>(RecoverySnapshot snapshot, Dictionary<Guid, T> transactions,
            uint epoch, Guid owner, bool client) where T : Transaction, new()
        {
            foreach (CrestOfferingFrame saved in snapshot.transactions)
            {
                T transaction;
                transactions.TryGetValue(saved.operation, out transaction);
                if (transaction != null && transaction.committed) continue;
                var frame = CrestOfferingWire.Copy(saved, saved.command);
                frame.epoch = epoch;
                if (transaction == null)
                {
                    transaction = new T();
                    transactions.Add(frame.operation, transaction);
                }
                transaction.frame = frame;
                transaction.committed = frame.command == CrestOfferingCommand.Commit;
                transaction.cancelled = false;
                transaction.pendingRequest = false;
                transaction.prepared = frame.offerings.ContainsKey(owner);
                transaction.expiresAt = 0f;
                transaction.retryAt = 0f;
                if (!client && !transaction.committed) transaction.cancelled = true;
            }
        }
    }
}
