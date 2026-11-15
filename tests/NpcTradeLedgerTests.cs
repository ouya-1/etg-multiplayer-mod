using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace EtgMultiplayer
{
    // Executes the real pure production codec and fragment assembler. No Unity/network
    // implementation is substituted here; this suite makes no claim of native play.
    internal static class NpcTradeLedgerTests
    {
        private static int checks;
        private static readonly Guid Host = new Guid("11111111-1111-4111-8111-111111111111");
        private static readonly Guid Participant = new Guid("22222222-2222-4222-8222-222222222222");
        private static readonly Guid Branch = new Guid("33333333-3333-4333-8333-333333333333");
        private static void Check(bool value, string reason)
        {
            if (!value) throw new Exception("ASSERT: " + reason);
            checks++;
        }
        private static void Refuses(Action action, string reason)
        {
            bool refused = false;
            try { action(); }
            catch (InvalidDataException) { refused = true; }
            catch (EndOfStreamException) { refused = true; }
            Check(refused, reason);
        }
        private static List<NpcTrade> One(NpcTrade value) { return new List<NpcTrade> { value }; }
        private static NpcTradePayment Ticket(bool authorized)
        {
            return new NpcTradePayment { id = Guid.NewGuid(), inventoryIndex = 1, equipment = new byte[] { 9, 8, 7 },
                stage = NpcTradePaymentStage.Reserved, local = NpcTradeLocalPayment.Waiting, authorized = authorized };
        }
        private static NpcTrade Draft(byte kind)
        {
            NpcTrade value = new NpcTrade { id = Guid.NewGuid(), host = Host, participant = Participant,
                branch = Branch, service = Guid.NewGuid(), epoch = 44, floor = 3, kind = kind,
                reusable = kind == 3, x = 12.25f, y = 26.5f };
            value.payments.Add(Ticket(false)); return value;
        }
        private static NpcTrade Paid(byte kind)
        {
            NpcTrade value = Draft(kind);
            if (kind == 1) value.payments.Add(Ticket(true));
            foreach (NpcTradePayment payment in value.payments)
            { payment.authorized = true; payment.stage = NpcTradePaymentStage.Paid; payment.local = NpcTradeLocalPayment.Paid; }
            return value;
        }
        private static NpcTrade Result(byte kind)
        {
            NpcTrade value = Paid(kind);
            NpcTradeCodec.CommitResult(value, 91, new byte[] { 4, 5, 6 }, value.x + 1f, value.y);
            return value;
        }
        private static byte[] CopyBytes(byte[] value) { return (byte[])value.Clone(); }
        private static int Assemblies(NpcTradeInbox inbox)
        {
            return ((ICollection)typeof(NpcTradeInbox).GetField("entries", BindingFlags.NonPublic | BindingFlags.Instance)
                .GetValue(inbox)).Count;
        }

        private static void Journals()
        {
            NpcTrade value = Draft(1);
            byte[] bytes = NpcTradeCodec.Encode(One(value));
            Check(bytes.Length == 4 + 120 + 24 + 3, "size accounting includes reservation flag and framing");
            Check(NpcTradeCodec.Same(bytes, NpcTradeCodec.Encode(NpcTradeCodec.Decode(bytes))), "canonical round trip");
            NpcTrade copy = NpcTradeCodec.Copy(value);
            copy.payments[0].equipment[0] = 33;
            Check(value.payments[0].equipment[0] == 9, "copy does not alias equipment");
            Check(NpcTradeCodec.Find(One(value), value.id) == value
                && NpcTradeCodec.FindPayment(One(value), value.payments[0].id) == value, "operation and payment lookup");
            Check(NpcTradeCodec.DecodeOptional(null).Count == 0 && NpcTradeCodec.Decode(NpcTradeCodec.Empty()).Count == 0,
                "optional empty journal is canonical");
            using (MemoryStream stream = new MemoryStream())
            {
                BinaryWriter writer = new BinaryWriter(stream); NpcTradeCodec.WriteJournal(writer, bytes);
                stream.Position = 0; Check(NpcTradeCodec.Same(bytes, NpcTradeCodec.ReadJournal(new BinaryReader(stream))),
                    "nested journal preserves exact body");
            }
            for (int n = 0; n < bytes.Length; n++)
            {
                byte[] shortBody = new byte[n]; Array.Copy(bytes, shortBody, n);
                Refuses(delegate { NpcTradeCodec.Decode(shortBody); }, "every truncated field refuses length " + n);
            }
            byte[] suffix = new byte[bytes.Length + 1]; Array.Copy(bytes, suffix, bytes.Length);
            Refuses(delegate { NpcTradeCodec.Decode(suffix); }, "trailing journal byte refuses");
            byte[] bad = CopyBytes(bytes); bad[0] = 2;
            Refuses(delegate { NpcTradeCodec.Decode(bad); }, "unknown inner format refuses");
            byte[] flag = CopyBytes(bytes); flag[91] = 2;
            Refuses(delegate { NpcTradeCodec.Decode(flag); }, "noncanonical service boolean refuses");
            byte[] reservation = CopyBytes(bytes); reservation[143] = 2;
            Refuses(delegate { NpcTradeCodec.Decode(reservation); }, "noncanonical authorization boolean refuses");
            NpcTradeCodec.ValidateOwner(bytes, Participant, 44, 3); checks++;
            Refuses(delegate { NpcTradeCodec.ValidateOwner(bytes, Host, 44, 3); }, "recipient substitution refuses");
            Refuses(delegate { NpcTradeCodec.ValidateOwner(bytes, Participant, 45, 3); }, "epoch substitution refuses");
            Refuses(delegate { NpcTradeCodec.ValidateOwner(bytes, Participant, 44, 2); }, "future floor refuses");
            Action<NpcTrade>[] invalid = {
                delegate(NpcTrade t) { t.host = Guid.Empty; }, delegate(NpcTrade t) { t.branch = Guid.Empty; },
                delegate(NpcTrade t) { t.participant = Guid.Empty; }, delegate(NpcTrade t) { t.service = Guid.Empty; },
                delegate(NpcTrade t) { t.epoch = 0; }, delegate(NpcTrade t) { t.floor = 65536; },
                delegate(NpcTrade t) { t.floor = 0; }, delegate(NpcTrade t) { t.kind = 4; },
                delegate(NpcTrade t) { t.x = float.NaN; }, delegate(NpcTrade t) { t.y = float.PositiveInfinity; },
                delegate(NpcTrade t) { t.rewardY = float.NegativeInfinity; },
                delegate(NpcTrade t) { t.payments[0].inventoryIndex = 128; },
                delegate(NpcTrade t) { t.payments[0].equipment = new byte[0]; },
                delegate(NpcTrade t) { t.payments[0].equipment = new byte[NpcTradeCodec.MaxEquipment + 1]; },
                delegate(NpcTrade t) { t.payments[0].stage = 0; },
                delegate(NpcTrade t) { t.payments[0].local = (NpcTradeLocalPayment)6; },
                delegate(NpcTrade t) { t.payments[0].local = NpcTradeLocalPayment.Prepared; },
                delegate(NpcTrade t) { t.payments[0].stage = NpcTradePaymentStage.Paid; },
                delegate(NpcTrade t) { t.claim = NpcTradeClaim.Committed; },
                delegate(NpcTrade t) { t.pickupId = 1; },
                delegate(NpcTrade t) { t.proposedResult = new byte[0]; }
            };
            foreach (Action<NpcTrade> change in invalid)
            {
                NpcTrade altered = NpcTradeCodec.Copy(value); change(altered);
                Refuses(delegate { NpcTradeCodec.Validate(One(altered)); }, "invalid journal field");
            }
            NpcTrade duplicate = NpcTradeCodec.Copy(value);
            Refuses(delegate { NpcTradeCodec.Validate(new List<NpcTrade> { value, duplicate }); }, "operation reuse refuses");
            duplicate.id = Guid.NewGuid();
            Refuses(delegate { NpcTradeCodec.Validate(new List<NpcTrade> { value, duplicate }); }, "cross-operation payment reuse refuses");
            List<NpcTrade> capacity = new List<NpcTrade>();
            for (int i = 0; i < 256; i++) capacity.Add(Draft(3));
            NpcTradeCodec.Validate(capacity); checks++;
            capacity[0].payments.Add(Ticket(false));
            Refuses(delegate { NpcTradeCodec.Validate(capacity); }, "global, not per-operation payment cap");
            capacity[0].payments.RemoveAt(1); capacity.Add(Draft(3));
            Refuses(delegate { NpcTradeCodec.Validate(capacity); }, "global operation cap");
            NpcTrade large = Draft(2); large.payments.Clear();
            for (int i = 0; i < 128; i++)
            { NpcTradePayment ticket = Ticket(false); ticket.equipment = new byte[8192]; large.payments.Add(ticket); }
            Refuses(delegate { NpcTradeCodec.Validate(One(large)); }, "validate rejects oversized journal BEFORE writer");
            large.payments.RemoveAt(127);
            Check(NpcTradeWire.Payload(large, Guid.Empty).Length <= NpcTradeCodec.MaxBytes,
                "every validated near-limit ledger also fits wire prefix");
        }

        private static void Transitions()
        {
            NpcTrade draft = Draft(1); NpcTradePayment ticket = draft.payments[0];
            Refuses(delegate { NpcTradeCodec.MarkPayment(draft, ticket.id, NpcTradePaymentStage.Paid); },
                "no native payment without host authorization");
            ticket.authorized = true;
            NpcTradeCodec.MarkPayment(draft, ticket.id, NpcTradePaymentStage.Paid);
            NpcTradeCodec.MarkPayment(draft, ticket.id, NpcTradePaymentStage.Paid); checks++;
            Refuses(delegate { NpcTradeCodec.MarkPayment(draft, ticket.id, NpcTradePaymentStage.Cancelled); }, "paid is terminal");
            Check(NpcTradeCodec.CanAppendPayment(draft), "normal first paid gun permits second native action");
            NpcTrade waiting = Draft(1); waiting.payments[0].authorized = true;
            waiting.payments[0].local = NpcTradeLocalPayment.Paid;
            Check(NpcTradeCodec.CanAwaitPaymentAuthority(waiting) && !NpcTradeCodec.CanAppendPayment(waiting),
                "local paid proof permits waiting, never a speculative second debit");
            waiting.payments[0].local = NpcTradeLocalPayment.Prepared;
            Check(!NpcTradeCodec.CanAwaitPaymentAuthority(waiting), "an unexecuted action cannot be skipped as a paid predecessor");
            waiting.payments[0].local = NpcTradeLocalPayment.Uncertain;
            Check(!NpcTradeCodec.CanAwaitPaymentAuthority(waiting), "unknown debit cannot authorize deferred continuation");
            waiting.payments[0].local = NpcTradeLocalPayment.Cancelled;
            Check(NpcTradeCodec.CanAwaitPaymentAuthority(waiting), "known no-debit cancellation can await its host echo");
            byte[] before = NpcTradeCodec.Encode(One(draft));
            Refuses(delegate { NpcTradeCodec.CommitResult(draft, 9, new byte[] { 1 }, 2, 3); }, "normal one-gun result refuses");
            Check(NpcTradeCodec.Same(before, NpcTradeCodec.Encode(One(draft))), "failed result commit leaves input untouched");
            foreach (byte kind in new byte[] { 1, 2, 3 })
            {
                NpcTrade value = Result(kind);
                Check(value.result != null && value.pickupId == 91, "paid native recipe commits kind " + kind);
                Check(NpcTradeCodec.HoldsService(value) == !value.reusable,
                    "unclaimed result releases only reusable service, not the reward");
                NpcTradeCodec.CommitResult(value, 91, new byte[] { 4, 5, 6 }, value.rewardX, value.rewardY); checks++;
                Refuses(delegate { NpcTradeCodec.CommitResult(value, 92, new byte[] { 4, 5, 6 }, value.rewardX, value.rewardY); },
                    "second result cannot replace pickup identity");
                Refuses(delegate { NpcTradeCodec.CommitResult(value, 91, new byte[] { 4, 5, 7 }, value.rewardX, value.rewardY); },
                    "second result cannot replace equipment");
                Refuses(delegate { NpcTradeCodec.CommitResult(value, 91, new byte[] { 4, 5, 6 }, value.rewardX + 1, value.rewardY); },
                    "second result cannot move committed position");
                Refuses(delegate { NpcTradeCodec.Acknowledge(value, Participant); }, "ACK cannot precede claim");
                Refuses(delegate { NpcTradeCodec.CommitClaim(value, Host); }, "other participant cannot claim");
                NpcTradeCodec.CommitClaim(value, Participant); NpcTradeCodec.CommitClaim(value, Participant);
                Check(value.claim == NpcTradeClaim.Committed, "claim is idempotent");
                Check(NpcTradeCodec.HoldsService(value) == !value.reusable,
                    "missing recipient ACK cannot retain reusable service");
                Refuses(delegate { NpcTradeCodec.Acknowledge(value, Host); }, "other participant cannot ACK");
                NpcTradeCodec.Acknowledge(value, Participant); NpcTradeCodec.Acknowledge(value, Participant);
                Check(value.claim == NpcTradeClaim.Acknowledged, "ACK is idempotent");
                Check(NpcTradeCodec.HoldsService(value) == !value.reusable, "only reusable completed service releases lease");
                Check(!NpcTradeCodec.CanAppendPayment(value), "one operation never rolls a second reward");
            }
            NpcTrade unknown = Draft(3); unknown.payments[0].authorized = true;
            NpcTradeCodec.MarkPayment(unknown, unknown.payments[0].id, NpcTradePaymentStage.Uncertain);
            Check(!NpcTradeCodec.CanAppendPayment(unknown) && NpcTradeCodec.HoldsService(unknown), "unknown debit is never a free retry");
            Refuses(delegate { NpcTradeCodec.MarkPayment(unknown, unknown.payments[0].id, NpcTradePaymentStage.Cancelled); },
                "unknown outcome cannot be timeout-refunded");
            Check(!NpcTradeCodec.CanAdvancePayment(NpcTradePaymentStage.Paid, NpcTradePaymentStage.Cancelled)
                && !NpcTradeCodec.CanAdvancePayment(NpcTradePaymentStage.Cancelled, NpcTradePaymentStage.Paid)
                && !NpcTradeCodec.CanAdvancePayment(NpcTradePaymentStage.Paid, NpcTradePaymentStage.Uncertain)
                && !NpcTradeCodec.CanAdvancePayment(NpcTradePaymentStage.Uncertain, NpcTradePaymentStage.Cancelled)
                && !NpcTradeCodec.CanAdvancePayment(NpcTradePaymentStage.Paid, NpcTradePaymentStage.Reserved)
                && !NpcTradeCodec.CanAdvancePayment(NpcTradePaymentStage.Uncertain, NpcTradePaymentStage.Reserved)
                && NpcTradeCodec.CanAdvancePayment(NpcTradePaymentStage.Reserved, NpcTradePaymentStage.Reserved)
                && NpcTradeCodec.CanAdvancePayment(NpcTradePaymentStage.Reserved, NpcTradePaymentStage.Paid),
                "settled receipts are never rewritten and unknown outcomes are never refunded");
            bool receiptAccepted = true;
            try { NpcTradeCodec.MarkPayment(unknown, unknown.payments[0].id, NpcTradePaymentStage.Paid); }
            catch (InvalidDataException error)
            {
                if (error.Message != "NPC trade: payment terminal conflict") throw;
                receiptAccepted = false;
            }
            Check(receiptAccepted && unknown.payments[0].stage == NpcTradePaymentStage.Paid
                && NpcTradeCodec.HoldsService(unknown),
                "the payer's later durable receipt is the evidence that resolves an unknown debit");
            NpcTrade cancelled = Draft(3);
            NpcTradeCodec.MarkPayment(cancelled, cancelled.payments[0].id, NpcTradePaymentStage.Cancelled);
            Check(!NpcTradeCodec.HoldsService(cancelled), "known unentered cancellation releases service");
            NpcTrade reusableMuncher = Paid(1); reusableMuncher.reusable = true;
            reusableMuncher.proposedResult = new byte[] { 4, 5, 6 };
            Check(NpcTradeCodec.HoldsService(reusableMuncher), "local proposal alone cannot release service");
            NpcTradeCodec.CommitResult(reusableMuncher, 91, reusableMuncher.proposedResult, 13, 26);
            Check(!NpcTradeCodec.HoldsService(NpcTradeCodec.Copy(reusableMuncher)),
                "reusable muncher remains released after durable journal round trip without ACK");
            for (int a = 0; a <= 5; a++) for (int b = 0; b <= 5; b++)
                Check(NpcTradeCodec.LocalPaymentSuccessor((NpcTradeLocalPayment)a, (NpcTradeLocalPayment)b)
                    == (a == b || (a < 3 && b >= a)), "complete local-state transition matrix " + a + "/" + b);
            NpcTrade original = Result(3);
            Action<NpcTrade>[] replacements = {
                delegate(NpcTrade t) { t.host = Guid.NewGuid(); }, delegate(NpcTrade t) { t.branch = Guid.NewGuid(); },
                delegate(NpcTrade t) { t.participant = Guid.NewGuid(); }, delegate(NpcTrade t) { t.service = Guid.NewGuid(); },
                delegate(NpcTrade t) { t.epoch++; }, delegate(NpcTrade t) { t.floor++; },
                delegate(NpcTrade t) { t.x++; }, delegate(NpcTrade t) { t.reusable = false; },
                delegate(NpcTrade t) { t.result[0]++; }, delegate(NpcTrade t) { t.rewardY++; },
                delegate(NpcTrade t) { t.payments[0].equipment[0]++; },
                delegate(NpcTrade t) { t.payments[0].id = Guid.NewGuid(); },
                delegate(NpcTrade t) { t.payments[0].authorized = false; },
                delegate(NpcTrade t) { t.payments[0].local = NpcTradeLocalPayment.Cancelled; }
            };
            foreach (Action<NpcTrade> change in replacements)
            {
                NpcTrade next = NpcTradeCodec.Copy(original); change(next);
                Refuses(delegate { NpcTradeCodec.ValidateSuccessor(One(original), One(next)); }, "successor identity/result/receipt cannot change");
            }
            Refuses(delegate { NpcTradeCodec.ValidateSuccessor(One(original), new List<NpcTrade>()); }, "retention cannot drop operation");
            NpcTrade proposal = Paid(3); proposal.proposedResult = new byte[] { 2, 9 }; proposal.rewardX = 3;
            NpcTrade replaced = NpcTradeCodec.Copy(proposal); replaced.proposedResult[0]++;
            Refuses(delegate { NpcTradeCodec.ValidateSuccessor(One(proposal), One(replaced)); }, "native proposal cannot be replaced");
            NpcTrade applied = Result(3); NpcTradeCodec.CommitClaim(applied, Participant); applied.localClaim = NpcTradeLocalClaim.Applied;
            NpcTrade regressed = NpcTradeCodec.Copy(applied); regressed.localClaim = NpcTradeLocalClaim.Prepared;
            Refuses(delegate { NpcTradeCodec.ValidateSuccessor(One(applied), One(regressed)); }, "applied receipt never regresses");
            NpcTrade orphan = Result(3); orphan.localClaim = NpcTradeLocalClaim.Prepared;
            Refuses(delegate { NpcTradeCodec.Validate(One(orphan)); }, "local preparation needs durable host commit");
        }

        private static void Wire()
        {
            NpcTrade trade = Draft(2); trade.payments[0].equipment = new byte[5000];
            byte[] payload = NpcTradeWire.Payload(trade, trade.payments[0].id);
            Guid payment; NpcTrade decoded = NpcTradeWire.ReadPayload(payload, out payment);
            Check(decoded.id == trade.id && payment == trade.payments[0].id, "wire preserves operation versus per-gun identity");
            List<byte[]> packets = NpcTradeWire.Encode(NpcTradeWire.Request, NpcTradeCommand.Reserve, payload);
            foreach (byte[] packet in packets)
                Check(NpcTradeWire.Complete(packet) && packet.Length + 36 <= 1200, "fragment fits real envelope/datagram budget");
            NpcTradeInbox inbox = new NpcTradeInbox(); NpcTradeCommand command; byte[] completed = null;
            for (int i = packets.Count - 1; i >= 0; i--) completed = inbox.Accept(Participant, 7, packets[i], 1, out command);
            Check(NpcTradeCodec.Same(completed, payload) && Assemblies(inbox) == 0, "out-of-order assembly completes and releases memory");
            Check(inbox.Accept(Guid.Empty, 7, packets[0], 1, out command) == null && Assemblies(inbox) == 0, "anonymous sender cannot allocate");
            Check(inbox.Accept(Participant, 0, packets[0], 1, out command) == null && Assemblies(inbox) == 0, "zero binding cannot allocate");
            Check(inbox.Accept(Participant, 7, packets[0], float.NaN, out command) == null && Assemblies(inbox) == 0, "nonfinite clock cannot allocate");
            inbox.Accept(Participant, 7, packets[0], 1, out command);
            inbox.Accept(Participant, 7, packets[0], 1, out command);
            Check(Assemblies(inbox) == 1, "duplicate fragment doesn't reserve second assembly");
            for (int i = 1; i < packets.Count; i++)
                Check(inbox.Accept(Participant, 8, packets[i], 2, out command) == null, "different origin binding cannot complete first stream");
            for (int i = 1; i < packets.Count; i++) completed = inbox.Accept(Participant, 7, packets[i], 2, out command);
            Check(NpcTradeCodec.Same(completed, payload), "original binding still completes"); inbox.Clear();
            inbox.Accept(Participant, 7, packets[0], 1, out command);
            for (int i = 1; i < packets.Count; i++) Check(inbox.Accept(Host, 7, packets[i], 2, out command) == null,
                "different participant cannot complete first stream"); inbox.Clear();
            byte[] conflict = CopyBytes(packets[0]); conflict[6] = (byte)NpcTradeCommand.Query;
            inbox.Accept(Participant, 7, packets[0], 1, out command);
            Check(inbox.Accept(Participant, 7, conflict, 1, out command) == null, "transfer command cannot change");
            byte[] corruptDuplicate = CopyBytes(packets[0]); corruptDuplicate[NpcTradeWire.Header] ^= 0x80;
            Check(inbox.Accept(Participant, 7, corruptDuplicate, 1, out command) == null, "changed duplicate payload refuses");
            for (int i = 1; i < packets.Count; i++) completed = inbox.Accept(Participant, 7, packets[i], 1, out command);
            Check(NpcTradeCodec.Same(completed, payload), "rejected duplicate cannot poison original");
            inbox.Clear(); byte[] corrupt = CopyBytes(packets[0]); corrupt[NpcTradeWire.Header] ^= 1;
            inbox.Accept(Participant, 7, corrupt, 1, out command);
            for (int i = 1; i < packets.Count; i++) completed = inbox.Accept(Participant, 7, packets[i], 1, out command);
            Check(completed == null && Assemblies(inbox) == 0, "full SHA mismatch never delivers payload and releases buffer");
            int[] badOffsets = { 0, 4, 5, 6, 7, 24, 28, 30 };
            foreach (int offset in badOffsets)
            {
                byte[] broken = CopyBytes(packets[0]); broken[offset] = 0xFF;
                if (offset == 24) Array.Copy(BitConverter.GetBytes(int.MaxValue), 0, broken, 24, 4);
                Check(!NpcTradeWire.Complete(broken), "shape rejects invalid header field at " + offset);
            }
            byte[] noId = CopyBytes(packets[0]); Array.Clear(noId, 8, 16);
            Check(!NpcTradeWire.Complete(noId), "transfer identity is required");
            Check(!NpcTradeWire.Complete(null) && !NpcTradeWire.Complete(new byte[64]), "short packet refuses");
            Refuses(delegate { NpcTradeWire.Encode(NpcTradeWire.Request, NpcTradeCommand.Rejected, payload); }, "request cannot spoof denial");
            Refuses(delegate { NpcTradeWire.Encode(NpcTradeWire.Request, NpcTradeCommand.CapacityRefused, payload); }, "request cannot spoof capacity refusal");
            Refuses(delegate { NpcTradeWire.Encode(NpcTradeWire.Request, NpcTradeCommand.Deferred, payload); }, "request cannot spoof transient authority status");
            foreach (NpcTradeCommand reply in new NpcTradeCommand[] { NpcTradeCommand.Rejected, NpcTradeCommand.CapacityRefused, NpcTradeCommand.Deferred })
                Check(NpcTradeWire.Complete(NpcTradeWire.Encode(NpcTradeWire.Reply, reply, payload)[0]), "explicit refusal has valid reply shape");
            inbox.Clear(); List<List<byte[]>> transfers = new List<List<byte[]>>();
            for (int i = 0; i < 9; i++) transfers.Add(NpcTradeWire.Encode(NpcTradeWire.Request, NpcTradeCommand.Query, payload));
            for (int i = 0; i < 9; i++) inbox.Accept(Participant, 7, transfers[i][0], 1, out command);
            Check(Assemblies(inbox) == 8, "assembly count is bounded");
            inbox.Accept(Participant, 7, transfers[8][0], 12, out command);
            Check(Assemblies(inbox) == 1, "expired assemblies free capacity");
            inbox.Accept(Participant, 7, transfers[0][0], 0, out command);
            Check(Assemblies(inbox) == 1, "clock rollback clears old deadlines");
            inbox.Clear(); byte[] huge = new byte[NpcTradeCodec.MaxBytes];
            for (int i = 0; i < 3; i++) inbox.Accept(Participant, 7,
                NpcTradeWire.Encode(NpcTradeWire.Request, NpcTradeCommand.Query, huge)[0], 1, out command);
            Check(Assemblies(inbox) == 2, "aggregate buffer bytes are bounded independently of count");
        }

        public static int Main()
        {
            int failures = 0, errors = 0;
            try
            {
                Journals(); Transitions(); Wire();
            }
            catch (Exception error)
            {
                if (error.Message.StartsWith("ASSERT: ", StringComparison.Ordinal)) failures++;
                else errors++;
                Console.Error.WriteLine(error);
            }
            Console.WriteLine("NPC_TRADE_LEDGER checks=" + checks + " failures=" + failures + " errors=" + errors
                + " nativeUnity=false realNetwork=false");
            return errors != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}
