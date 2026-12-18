using System;
using System.Collections.Generic;
using System.IO;

namespace EtgMultiplayer
{
    internal static class NpcTradeStorageFlow
    {
        internal interface IHostWriter
        {
            int Generation { get; }
            bool Current { get; }
            byte[] CapturePayload();
            byte[] ReadPrevious(out bool exists);
            void ValidatePrevious(byte[] previous);
            void Write(byte[] payload);
        }

        internal static bool PersistHostJournal<T>(T writer) where T : struct, IHostWriter
        {
            int generation = writer.Generation;
            if (!writer.Current) return false;
            byte[] payload = writer.CapturePayload();
            // Inventory serialization can run native code. A stale snapshot must not even read the store.
            if (!writer.Current || !NpcHostJournalPolicy.SameGeneration(generation, writer.Generation)) return false;
            bool exists;
            byte[] previous = writer.ReadPrevious(out exists);
            if (exists)
            {
                RequireRecovery(previous != null, "Invalid existing NPC host journal; preserved.");
                writer.ValidatePrevious(previous);
            }
            if (!NpcHostJournalPolicy.SamePayload(previous, payload)) writer.Write(payload);
            return true;
        }

        internal static void ValidateHostTransactions(byte[] transactions, Guid host, Guid branch, uint epoch, int floor)
        {
            foreach (NpcTrade trade in NpcTradeCodec.DecodeOptional(transactions))
                RequireRecovery(trade.host == host && trade.branch == branch && trade.epoch == epoch && trade.floor <= floor,
                    "Foreign NPC transaction authority.");
        }

        internal static void RecoverLocalEvidence(NpcTrade trade, HashSet<Guid> recoveredClaims)
        {
            // An interrupted native debit is not a new permission to invoke the action.
            foreach (NpcTradePayment payment in trade.payments)
                if (payment.local == NpcTradeLocalPayment.Executing) payment.local = NpcTradeLocalPayment.Uncertain;
            if (trade.localClaim == NpcTradeLocalClaim.Prepared) recoveredClaims.Add(trade.id);
        }

        internal static List<NpcTrade> MergeHostRestore(List<NpcTrade> authority, List<NpcTrade> restored)
        {
            foreach (NpcTrade local in restored)
            {
                NpcTrade match = NpcTradeCodec.Find(authority, local.id);
                if (match == null && NpcCheckpointTrades.HarmlessUnreserved(local)) continue;
                RequireRecovery(match != null && NpcTradeCodec.SameIdentity(match, local),
                    "NPC checkpoint recipient has no matching host authority.");
                MergeLocalEvidence(match, local);
            }
            return authority;
        }

        internal static void MergeLocalEvidence(NpcTrade target, NpcTrade local)
        {
            foreach (NpcTradePayment payment in local.payments)
            {
                NpcTradePayment next = target.Payment(payment.id);
                if (next == null && !payment.authorized
                    && (payment.local == NpcTradeLocalPayment.Waiting || payment.local == NpcTradeLocalPayment.Cancelled))
                {
                    target.payments.Add(new NpcTradePayment { id = payment.id, inventoryIndex = payment.inventoryIndex,
                        equipment = (byte[])payment.equipment.Clone(), stage = payment.stage, local = payment.local });
                    continue;
                }
                RequireRecovery(next != null && next.inventoryIndex == payment.inventoryIndex
                    && NpcTradeCodec.Same(next.equipment, payment.equipment), "NPC payment reply changed its receipt.");
                RequireRecovery(NpcTradeCodec.LocalPaymentSuccessor(next.local, payment.local),
                    "NPC local payment evidence regressed.");
                next.local = payment.local; next.authorized |= payment.authorized;
            }
            RequireRecovery(local.localClaim >= target.localClaim, "NPC local claim evidence regressed.");
            target.localClaim = local.localClaim;
        }

        internal static void RebaseHostTrade(NpcTrade trade, uint epoch, Guid branch)
        {
            trade.epoch = epoch; trade.branch = branch;
            foreach (NpcTradePayment payment in trade.payments)
                if (payment.stage == NpcTradePaymentStage.Reserved)
                {
                    payment.stage = payment.authorized ? NpcTradePaymentStage.Uncertain : NpcTradePaymentStage.Cancelled;
                    if (!payment.authorized) payment.local = NpcTradeLocalPayment.Cancelled;
                }
        }

        internal static void RebaseRecipient(List<NpcTrade> local, NpcTradeJournalManager journal, uint epoch, Guid branch)
        {
            foreach (NpcTrade trade in local)
            {
                trade.epoch = epoch; trade.branch = branch;
                NpcTrade authority = journal.Find(trade.id);
                RequireRecovery((authority != null && NpcTradeCodec.SameIdentity(authority, trade))
                    || NpcCheckpointTrades.HarmlessUnreserved(trade),
                    "NPC participant checkpoint is not represented by host authority.");
            }
        }

        private static void RequireRecovery(bool valid, string message)
        {
            if (!valid) throw new InvalidDataException(message);
        }
    }
}
