using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    internal static class NpcTradeAdmissionPolicy
    {
        internal static byte MuncherKind(int required) { return (byte)(required == 2 ? 1 : 2); }
        internal static bool UniqueCandidate(NpcTrade trade, byte kind, bool reusable, bool alreadyFound)
        { return kind == trade.kind && reusable == trade.reusable && !alreadyFound; }
        internal static bool InRange(NpcTrade trade, float x, float y)
        { return !(Math.Abs(x - trade.x) > 0.0625f || Math.Abs(y - trade.y) > 0.0625f); }
        internal static bool SameGun(object current, object captured) { return ReferenceEquals(current, captured); }

        internal static bool SelectRequest(NpcTradeJournalManager journal, Guid participant, Guid service,
            Func<Guid> branch, uint epoch, int floor, out NpcTrade request, out Guid awaitOperation)
        {
            request = null; awaitOperation = Guid.Empty;
            foreach (NpcTrade known in journal)
            {
                if (known.participant != participant || known.service != service || known.branch != branch()
                    || known.epoch != epoch || known.floor != floor || known.result != null
                    || !NpcTradeCodec.HoldsService(known)) continue;
                if (request != null) return false;
                if (!NpcTradeCodec.CanAppendPayment(known))
                {
                    if (!NpcTradeCodec.CanAwaitPaymentAuthority(known)) return false;
                    awaitOperation = known.id; return true;
                }
                request = NpcTradeCodec.Copy(known);
            }
            return true;
        }

        // Consume the activation before native capture, which may reenter synchronously.
        internal static bool BeginSubmission(ref bool submitted)
        {
            if (submitted) return false;
            submitted = true; return true;
        }

        internal static void Submit(NpcTradeJournalManager journal, NpcTrade request, bool client,
            Func<byte[]> capture, Func<byte[], bool> canMap, Func<int> index, Func<bool> current,
            Action<Guid> admitted, Func<bool> persist, Action<Guid> send, Action<Guid> reserve)
        {
            int generation = journal.Generation;
            byte[] equipment = capture();
            if (!canMap(equipment)) return;
            foreach (NpcTradePayment prior in request.payments)
                if (!canMap(prior.equipment)) return;
            NpcTradePayment ticket = new NpcTradePayment { id = Guid.NewGuid(), inventoryIndex = index(),
                equipment = equipment, stage = NpcTradePaymentStage.Reserved, local = NpcTradeLocalPayment.Waiting };
            // The request is detached from the journal. No native inventory operation is performed here.
            request.payments.Add(ticket);
            NpcTradeCodec.Validate(new List<NpcTrade> { request });
            if (!current() || journal.Generation != generation) return;
            if (client)
            {
                List<NpcTrade> next = journal.Snapshot();
                next.RemoveAll(delegate(NpcTrade value) { return value.id == request.id; }); next.Add(request);
                NpcTradeCodec.Validate(next);
                if (!journal.TryPublish(generation, next)) return;
                admitted(ticket.id);
                if (persist()) send(ticket.id);
            }
            else { admitted(ticket.id); reserve(ticket.id); }
        }

        internal static bool Prepare(NpcTradeJournalManager journal, NpcTrade authority, Guid payment)
        {
            NpcTrade local = journal.Find(authority.id);
            NpcTradePayment ticket = local == null ? null : local.Payment(payment);
            NpcTradePayment confirmed = authority.Payment(payment);
            if (ticket == null || confirmed == null || !confirmed.authorized
                || ticket.stage != NpcTradePaymentStage.Reserved) return false;
            ticket.authorized = true;
            if (ticket.local == NpcTradeLocalPayment.Waiting)
            { ticket.local = NpcTradeLocalPayment.Prepared; journal.RecordChange(); }
            return true;
        }
    }
}
