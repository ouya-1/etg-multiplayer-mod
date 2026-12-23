using System;
using System.Collections.Generic;
using System.IO;

namespace EtgMultiplayer
{
    internal static class NpcCheckpointTrades
    {
        // The barrier captures the departing floor; its destination has not started yet.
        internal static bool InSnapshot(uint recordEpoch, int recordFloor, uint epoch, int destinationFloor)
        {
            return recordEpoch == epoch && recordFloor < destinationFloor;
        }

        internal static bool HarmlessUnreserved(NpcTrade trade)
        {
            if (trade.result != null || trade.proposedResult != null || trade.claim != NpcTradeClaim.None) return false;
            foreach (NpcTradePayment payment in trade.payments)
                if (payment.local != NpcTradeLocalPayment.Waiting && payment.local != NpcTradeLocalPayment.Cancelled) return false;
            return true;
        }

        internal static List<NpcTrade> ReadAuthority(byte[] journal, Guid host, Guid branch, uint epoch, int destinationFloor)
        {
            List<NpcTrade> authority = NpcTradeCodec.DecodeOptional(journal);
            foreach (NpcTrade trade in authority)
                if (trade.host != host || trade.branch != branch || !InSnapshot(trade.epoch, trade.floor, epoch, destinationFloor))
                    throw new InvalidDataException("NPC host authority is outside the coherent checkpoint.");
            return authority;
        }

        internal static void ValidateRecipient(List<NpcTrade> authority, byte[] journal)
        {
            foreach (NpcTrade local in NpcTradeCodec.DecodeOptional(journal))
            {
                NpcTrade host = NpcTradeCodec.Find(authority, local.id);
                if ((host == null || !NpcTradeCodec.SameIdentity(host, local)) && !HarmlessUnreserved(local))
                    throw new InvalidDataException("NPC recipient checkpoint has no host reservation.");
                if (host == null) continue;
                foreach (NpcTradePayment payment in local.payments)
                {
                    NpcTradePayment stored = host.Payment(payment.id);
                    if (stored == null && !payment.authorized
                        && (payment.local == NpcTradeLocalPayment.Waiting || payment.local == NpcTradeLocalPayment.Cancelled)) continue;
                    if (stored == null || stored.inventoryIndex != payment.inventoryIndex
                        || !NpcTradeCodec.Same(stored.equipment, payment.equipment))
                        throw new InvalidDataException("NPC recipient checkpoint payment disagrees with the host.");
                }
                if (local.result != null && (host.pickupId != local.pickupId || !NpcTradeCodec.Same(host.result, local.result)))
                    throw new InvalidDataException("NPC recipient checkpoint result disagrees with the host.");
                if (host.claim < local.claim)
                    throw new InvalidDataException("NPC recipient claim precedes its authority.");
            }
        }

        // Only decoded copies are rebased; original journals stay intact until the whole roster is ready.
        internal static byte[] Rebase(List<NpcTrade> trades, uint epoch)
        {
            foreach (NpcTrade trade in trades) trade.epoch = epoch;
            return NpcTradeCodec.Encode(trades);
        }
    }
}
