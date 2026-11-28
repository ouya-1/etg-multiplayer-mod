using System;
using System.Collections.Generic;
using System.IO;

namespace EtgMultiplayer
{
    // Native execution belongs to the explicitly nominated participant. The host owns the
    // reservation and the immutable result/claim, not a second call to the native loot RNG.
    // No timeout transition removes a payment or creates a replacement reward.
    internal enum NpcTradePaymentStage : byte { Reserved = 1, Paid = 2, Cancelled = 3, Uncertain = 4 }
    internal enum NpcTradeLocalPayment : byte { Waiting = 0, Prepared = 1, Executing = 2, Paid = 3, Cancelled = 4, Uncertain = 5 }
    internal enum NpcTradeClaim : byte { None = 0, Committed = 1, Acknowledged = 2 }
    internal enum NpcTradeLocalClaim : byte { None = 0, Prepared = 1, Applied = 2 }

    internal sealed class NpcTradePayment
    {
        public Guid id;
        public int inventoryIndex;
        public byte[] equipment;
        public NpcTradePaymentStage stage;
        public NpcTradeLocalPayment local;
        public bool authorized;
    }

    internal sealed class NpcTrade
    {
        public Guid id, host, branch, participant, service;
        public uint epoch;
        public int floor, pickupId;
        public byte kind; // 1 ordinary muncher, 2 evil muncher, 3 witch
        public bool reusable;
        public float x, y, rewardX, rewardY;
        public byte[] result, proposedResult;
        public NpcTradeClaim claim;
        public NpcTradeLocalClaim localClaim;
        public readonly List<NpcTradePayment> payments = new List<NpcTradePayment>();

        public NpcTradePayment Payment(Guid id)
        {
            foreach (NpcTradePayment payment in payments) if (payment.id == id) return payment;
            return null;
        }
    }

    // Pure, bounded, versioned data model. Unity references and network slot numbers are
    // deliberately absent. All mutations happen to a copy; the adapter publishes it only
    // after an atomic durable write (and checks the world generation again afterwards).
    internal static class NpcTradeCodec
    {
        public const ushort Format = 1;
        public const int MaxTrades = 256, MaxPayments = 256, MaxEquipment = 8192, MaxBytes = 1024 * 1024;

        public static void Require(bool value, string reason)
        {
            if (!value) throw new InvalidDataException("NPC trade: " + reason);
        }

        public static bool Same(byte[] a, byte[] b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        public static void Validate(IList<NpcTrade> trades)
        {
            Require(trades != null && trades.Count <= MaxTrades, "trade capacity");
            HashSet<Guid> ids = new HashSet<Guid>(), payments = new HashSet<Guid>();
            HashSet<int> pickups = new HashSet<int>();
            int paymentCount = 0;
            long encodedBytes = 4;
            foreach (NpcTrade trade in trades)
            {
                Require(trade != null && trade.id != Guid.Empty && ids.Add(trade.id), "duplicate or empty operation");
                Require(trade.host != Guid.Empty && trade.branch != Guid.Empty && trade.participant != Guid.Empty
                    && trade.service != Guid.Empty && trade.epoch != 0 && trade.floor > 0 && trade.floor <= ushort.MaxValue,
                    "authority identity");
                Require(trade.kind >= 1 && trade.kind <= 3 && !float.IsNaN(trade.x) && !float.IsInfinity(trade.x)
                    && !float.IsNaN(trade.y) && !float.IsInfinity(trade.y), "service definition");
                Require(trade.payments.Count > 0 && trade.payments.Count <= MaxPayments
                    && (paymentCount += trade.payments.Count) <= MaxPayments, "payment capacity");
                int paid = 0, unresolved = 0;
                foreach (NpcTradePayment payment in trade.payments)
                {
                    Require(payment != null && payment.id != Guid.Empty && payments.Add(payment.id), "payment identity");
                    Require(payment.inventoryIndex >= 0 && payment.inventoryIndex < 128 && payment.equipment != null
                        && payment.equipment.Length > 0 && payment.equipment.Length <= MaxEquipment, "payment equipment");
                    Require(payment.stage >= NpcTradePaymentStage.Reserved && payment.stage <= NpcTradePaymentStage.Uncertain
                        && payment.local >= NpcTradeLocalPayment.Waiting && payment.local <= NpcTradeLocalPayment.Uncertain,
                        "payment state");
                    Require(payment.authorized || ((payment.stage == NpcTradePaymentStage.Reserved
                        || payment.stage == NpcTradePaymentStage.Cancelled)
                        && (payment.local == NpcTradeLocalPayment.Waiting || payment.local == NpcTradeLocalPayment.Cancelled)),
                        "native payment lacks a host reservation");
                    encodedBytes += 24L + payment.equipment.Length;
                    if (payment.stage == NpcTradePaymentStage.Paid) paid++;
                    if (payment.stage == NpcTradePaymentStage.Reserved || payment.stage == NpcTradePaymentStage.Uncertain) unresolved++;
                    Require(!(payment.stage == NpcTradePaymentStage.Cancelled && payment.local == NpcTradeLocalPayment.Paid),
                        "cancelled payment is locally paid");
                }
                Require(!float.IsNaN(trade.rewardX) && !float.IsInfinity(trade.rewardX)
                    && !float.IsNaN(trade.rewardY) && !float.IsInfinity(trade.rewardY)
                    && (trade.proposedResult == null || (trade.proposedResult.Length > 0
                        && trade.proposedResult.Length <= MaxEquipment)), "proposed result");
                Require(trade.claim >= NpcTradeClaim.None && trade.claim <= NpcTradeClaim.Acknowledged
                    && trade.localClaim >= NpcTradeLocalClaim.None && trade.localClaim <= NpcTradeLocalClaim.Applied, "claim state");
                encodedBytes += 120L + (trade.proposedResult == null ? 0 : trade.proposedResult.Length)
                    + (trade.result == null ? 0 : trade.result.Length);
                Require(encodedBytes <= MaxBytes - 16, "journal capacity");
                if (trade.result == null)
                    Require(trade.pickupId == 0 && trade.claim == NpcTradeClaim.None
                        && trade.localClaim == NpcTradeLocalClaim.None, "claim without result");
                else
                {
                    Require(trade.result.Length > 0 && trade.result.Length <= MaxEquipment && trade.pickupId > 0
                        && pickups.Add(trade.pickupId), "result identity");
                    Require(trade.proposedResult == null || Same(trade.proposedResult, trade.result),
                        "native result differs from proposal");
                    Require(unresolved == 0 && (trade.kind == 1 ? paid == 2 : trade.kind == 3 ? paid == 1 : paid >= 1),
                        "result without paid native recipe");
                    Require(trade.localClaim == NpcTradeLocalClaim.None || trade.claim != NpcTradeClaim.None,
                        "local claim lacks host commit");
                }
            }
        }

        // Only equipment blobs contain pickup template references. The result's pickupId
        // names a world entity and stays in the same namespace on disk and on the wire.
        public static byte[] Encode(IList<NpcTrade> trades, Func<byte[], bool, byte[]> projectEquipment = null)
        {
            Validate(trades);
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(Format);
                writer.Write((ushort)trades.Count);
                foreach (NpcTrade trade in trades)
                {
                    WriteGuid(writer, trade.id); WriteGuid(writer, trade.host); WriteGuid(writer, trade.branch);
                    WriteGuid(writer, trade.participant); WriteGuid(writer, trade.service);
                    writer.Write(trade.epoch); writer.Write((ushort)trade.floor); writer.Write(trade.kind);
                    writer.Write((byte)(trade.reusable ? 1 : 0)); writer.Write(trade.x); writer.Write(trade.y);
                    writer.Write(trade.pickupId); writer.Write((byte)trade.claim); writer.Write((byte)trade.localClaim);
                    writer.Write(trade.rewardX); writer.Write(trade.rewardY); WriteBytes(writer, trade.proposedResult, projectEquipment);
                    WriteBytes(writer, trade.result, projectEquipment); writer.Write((ushort)trade.payments.Count);
                    foreach (NpcTradePayment payment in trade.payments)
                    {
                        WriteGuid(writer, payment.id); writer.Write((byte)payment.inventoryIndex);
                        writer.Write((byte)payment.stage); writer.Write((byte)payment.local);
                        writer.Write((byte)(payment.authorized ? 1 : 0)); WriteBytes(writer, payment.equipment, projectEquipment);
                    }
                }
                Require(stream.Length <= MaxBytes, "journal capacity");
                return stream.ToArray();
            }
        }

        public static List<NpcTrade> Decode(byte[] bytes, Func<byte[], bool, byte[]> projectEquipment = null)
        {
            Require(bytes != null && bytes.Length >= 4 && bytes.Length <= MaxBytes, "journal length");
            using (MemoryStream stream = new MemoryStream(bytes, false))
            using (BinaryReader reader = new BinaryReader(stream))
            {
                Require(reader.ReadUInt16() == Format, "journal format");
                int count = reader.ReadUInt16();
                Require(count <= MaxTrades, "trade capacity");
                List<NpcTrade> trades = new List<NpcTrade>();
                for (int i = 0; i < count; i++)
                {
                    NpcTrade trade = new NpcTrade();
                    trade.id = ReadGuid(reader); trade.host = ReadGuid(reader); trade.branch = ReadGuid(reader);
                    trade.participant = ReadGuid(reader); trade.service = ReadGuid(reader);
                    trade.epoch = reader.ReadUInt32(); trade.floor = reader.ReadUInt16(); trade.kind = reader.ReadByte();
                    byte reusable = reader.ReadByte(); Require(reusable <= 1, "reusable flag"); trade.reusable = reusable == 1;
                    trade.x = reader.ReadSingle(); trade.y = reader.ReadSingle(); trade.pickupId = reader.ReadInt32();
                    trade.claim = (NpcTradeClaim)reader.ReadByte(); trade.localClaim = (NpcTradeLocalClaim)reader.ReadByte();
                    trade.rewardX = reader.ReadSingle(); trade.rewardY = reader.ReadSingle(); trade.proposedResult = ReadBytes(reader, projectEquipment);
                    trade.result = ReadBytes(reader, projectEquipment); int payments = reader.ReadUInt16();
                    Require(payments > 0 && payments <= MaxPayments, "payment capacity");
                    for (int j = 0; j < payments; j++)
                    {
                        NpcTradePayment payment = new NpcTradePayment { id = ReadGuid(reader), inventoryIndex = reader.ReadByte(),
                            stage = (NpcTradePaymentStage)reader.ReadByte(), local = (NpcTradeLocalPayment)reader.ReadByte() };
                        byte authorized = reader.ReadByte(); Require(authorized <= 1, "reservation flag");
                        payment.authorized = authorized == 1; payment.equipment = ReadBytes(reader, projectEquipment); trade.payments.Add(payment);
                    }
                    trades.Add(trade);
                }
                Require(stream.Position == stream.Length, "trailing journal data");
                Validate(trades);
                return trades;
            }
        }

        public static byte[] Empty() { return Encode(new List<NpcTrade>()); }
        public static List<NpcTrade> DecodeOptional(byte[] bytes)
        {
            return bytes == null || bytes.Length == 0 ? new List<NpcTrade>() : Decode(bytes);
        }
        public static byte[] WriteJournal(BinaryWriter writer, byte[] bytes, Func<byte[], bool, byte[]> projectEquipment = null)
        {
            byte[] value = bytes == null || bytes.Length == 0 ? Empty() : bytes;
            List<NpcTrade> trades = Decode(value);
            if (projectEquipment != null && trades.Count != 0) value = Encode(trades, projectEquipment);
            writer.Write(value.Length); writer.Write(value);
            return value;
        }
        public static byte[] ReadJournal(BinaryReader reader, Func<byte[], bool, byte[]> projectEquipment = null)
        {
            int length = reader.ReadInt32(); Require(length >= 4 && length <= MaxBytes, "nested journal length");
            byte[] value = reader.ReadBytes(length); Require(value.Length == length, "truncated nested journal");
            List<NpcTrade> trades = Decode(value, projectEquipment);
            return projectEquipment != null && trades.Count != 0 ? Encode(trades) : value;
        }
        public static void ValidateOwner(byte[] bytes, Guid participant, uint epoch, int floor)
        {
            foreach (NpcTrade trade in DecodeOptional(bytes))
                Require(trade.participant == participant && trade.epoch == epoch && trade.floor <= floor,
                    "recipient journal binding");
        }

        public static List<NpcTrade> Copy(IList<NpcTrade> trades) { return Decode(Encode(trades)); }
        public static NpcTrade Copy(NpcTrade trade) { return Copy(new List<NpcTrade> { trade })[0]; }
        public static NpcTrade Find(IList<NpcTrade> trades, Guid id)
        {
            foreach (NpcTrade trade in trades) if (trade.id == id) return trade;
            return null;
        }
        public static NpcTrade FindPayment(IList<NpcTrade> trades, Guid payment)
        {
            foreach (NpcTrade trade in trades) if (trade.Payment(payment) != null) return trade;
            return null;
        }

        public static bool SameIdentity(NpcTrade a, NpcTrade b)
        {
            return a != null && b != null && a.id == b.id && a.host == b.host && a.branch == b.branch
                && a.participant == b.participant && a.service == b.service && a.epoch == b.epoch
                && a.floor == b.floor && a.kind == b.kind && a.reusable == b.reusable && a.x == b.x && a.y == b.y;
        }

        public static bool CanAwaitPaymentAuthority(NpcTrade trade)
        {
            if (trade.result != null || trade.proposedResult != null) return false;
            bool waiting = false;
            foreach (NpcTradePayment payment in trade.payments)
            {
                if (payment.stage == NpcTradePaymentStage.Uncertain || payment.local == NpcTradeLocalPayment.Uncertain)
                    return false;
                if (payment.stage != NpcTradePaymentStage.Reserved) continue;
                // Waiting for a durable receipt is not permission to debit the next gun.
                // No next nonce is issued until the preceding native debit/cancel is settled.
                if (payment.local != NpcTradeLocalPayment.Paid && payment.local != NpcTradeLocalPayment.Cancelled)
                    return false;
                waiting = true;
            }
            return waiting;
        }

        public static bool CanAppendPayment(NpcTrade trade)
        {
            // Native result capture freezes the paid recipe before its host echo arrives.
            if (trade.result != null || trade.proposedResult != null) return false;
            int paid = 0;
            foreach (NpcTradePayment payment in trade.payments)
            {
                if (payment.stage == NpcTradePaymentStage.Reserved || payment.stage == NpcTradePaymentStage.Uncertain) return false;
                if (payment.stage == NpcTradePaymentStage.Paid) paid++;
            }
            return trade.kind == 2 || paid < (trade.kind == 1 ? 2 : 1);
        }

        public static bool HoldsService(NpcTrade trade)
        {
            // A durable result ends this service operation, not its recipient's claim.
            // Native cycle readiness remains enforced separately at the debit boundary.
            if (trade.result != null) return !trade.reusable;
            foreach (NpcTradePayment payment in trade.payments)
                if (payment.stage != NpcTradePaymentStage.Cancelled) return true;
            return false;
        }

        public static bool CanAdvancePayment(NpcTradePaymentStage current, NpcTradePaymentStage next)
        {
            if (current == next) return true;
            // `Uncertain` is the authority's own post-recovery admission that an AUTHORIZED
            // debit outcome is unknown (src/EtgMultiplayerNpcTradeStorage.cs:310). It is not
            // the payer's terminal claim: the payer's later durable receipt is the only proof
            // that the gun actually left the inventory, so that receipt resolves the unknown.
            // Nothing else moves. An unknown outcome is never timeout-refunded, and a settled
            // Paid/Cancelled receipt is never rewritten or rolled back to Reserved.
            if (current == NpcTradePaymentStage.Uncertain && next == NpcTradePaymentStage.Paid) return true;
            return current == NpcTradePaymentStage.Reserved && next != NpcTradePaymentStage.Reserved;
        }

        public static void MarkPayment(NpcTrade trade, Guid id, NpcTradePaymentStage next)
        {
            NpcTradePayment payment = trade.Payment(id);
            Require(payment != null && trade.result == null && next >= NpcTradePaymentStage.Reserved
                && next <= NpcTradePaymentStage.Uncertain && (payment.authorized || next == NpcTradePaymentStage.Cancelled),
                "payment not reserved");
            if (payment.stage == next) return;
            Require(CanAdvancePayment(payment.stage, next), "payment terminal conflict");
            payment.stage = next;
        }

        public static void CommitResult(NpcTrade trade, int pickupId, byte[] result, float x, float y)
        {
            if (trade.result != null)
            {
                Require(trade.pickupId == pickupId && Same(trade.result, result)
                    && trade.rewardX == x && trade.rewardY == y, "different second native result");
                return;
            }
            NpcTrade candidate = Copy(trade);
            candidate.result = result == null ? null : (byte[])result.Clone();
            candidate.pickupId = pickupId; candidate.rewardX = x; candidate.rewardY = y;
            Validate(new List<NpcTrade> { candidate });
            trade.result = candidate.result; trade.pickupId = pickupId; trade.rewardX = x; trade.rewardY = y;
        }

        public static void CommitClaim(NpcTrade trade, Guid participant)
        {
            Require(trade.participant == participant && trade.result != null, "unowned or missing reward");
            if (trade.claim == NpcTradeClaim.None) trade.claim = NpcTradeClaim.Committed;
        }

        public static void Acknowledge(NpcTrade trade, Guid participant)
        {
            Require(trade.participant == participant && trade.result != null && trade.claim != NpcTradeClaim.None,
                "ACK without committed claim");
            trade.claim = NpcTradeClaim.Acknowledged;
        }

        // Check the predecessor before replacing an existing on-disk authority journal.
        // Only local evidence may be stronger in the recipient's journal; neither endpoint
        // can retract a published payment, replace a reward, or move a terminal backwards.
        public static void ValidateSuccessor(IList<NpcTrade> before, IList<NpcTrade> after)
        {
            Validate(before); Validate(after);
            foreach (NpcTrade old in before)
            {
                NpcTrade next = Find(after, old.id);
                Require(SameIdentity(old, next), "lost or rebound operation");
                Require(next.claim >= old.claim && next.localClaim >= old.localClaim, "claim regression");
                if (old.result != null) Require(next.pickupId == old.pickupId && Same(next.result, old.result)
                    && next.rewardX == old.rewardX && next.rewardY == old.rewardY, "result replacement");
                if (old.proposedResult != null) Require(Same(next.proposedResult, old.proposedResult)
                    && next.rewardX == old.rewardX && next.rewardY == old.rewardY, "native proposal replacement");
                foreach (NpcTradePayment payment in old.payments)
                {
                    NpcTradePayment current = next.Payment(payment.id);
                    Require(current != null && current.inventoryIndex == payment.inventoryIndex
                        && Same(current.equipment, payment.equipment), "lost or rebound payment");
                    Require(CanAdvancePayment(payment.stage, current.stage),
                        "payment terminal regression");
                    Require(!payment.authorized || current.authorized, "reservation revoked");
                    Require(LocalPaymentSuccessor(payment.local, current.local), "local evidence regression");
                }
            }
        }

        public static bool LocalPaymentSuccessor(NpcTradeLocalPayment before, NpcTradeLocalPayment after)
        {
            if (before == after) return true;
            if (before == NpcTradeLocalPayment.Paid || before == NpcTradeLocalPayment.Cancelled
                || before == NpcTradeLocalPayment.Uncertain) return false;
            return after >= before && after <= NpcTradeLocalPayment.Uncertain;
        }

        public static void WriteGuid(BinaryWriter writer, Guid id) { writer.Write(id.ToByteArray()); }
        public static Guid ReadGuid(BinaryReader reader)
        {
            byte[] value = reader.ReadBytes(16); Require(value.Length == 16, "truncated identity"); return new Guid(value);
        }
        private static void WriteBytes(BinaryWriter writer, byte[] bytes, Func<byte[], bool, byte[]> projectEquipment)
        {
            if (projectEquipment != null && bytes != null) bytes = projectEquipment(bytes, true);
            Require(bytes == null || bytes.Length <= MaxEquipment, "equipment capacity");
            writer.Write(bytes == null ? -1 : bytes.Length); if (bytes != null) writer.Write(bytes);
        }
        private static byte[] ReadBytes(BinaryReader reader, Func<byte[], bool, byte[]> projectEquipment)
        {
            int length = reader.ReadInt32(); if (length == -1) return null;
            Require(length > 0 && length <= MaxEquipment, "equipment length");
            byte[] bytes = reader.ReadBytes(length); Require(bytes.Length == length, "truncated equipment");
            if (projectEquipment != null)
            {
                // Projected receipts may be shared; the decoded trade owns its ReadBytes buffer.
                byte[] local = projectEquipment(bytes, false);
                if (local != bytes) Buffer.BlockCopy(local, 0, bytes, 0, bytes.Length);
            }
            return bytes;
        }
    }
}
