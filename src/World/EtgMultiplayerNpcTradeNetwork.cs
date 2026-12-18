using System;
using System.Collections.Generic;
using UnityEngine;
using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;
using Port = EtgMultiplayer.EtgMultiplayerPlugin.NpcTradeMessagePort;

namespace EtgMultiplayer
{
    // Owns NPC trade message policy, not a wallet or process-wide session state.
    internal static class NpcTradeMessageFlow
    {
        private sealed class NpcTradeNativeNotReadyException : Exception
        {
            public NpcTradeNativeNotReadyException() : base("NPC native service or pose is not yet ready.") { }
        }

        internal sealed class Outbound
        {
            public PeerHandle destination;
            public Guid operation, payment;
            public byte type;
            public NpcTradeCommand command;
            public List<byte[]> packets;
            public int index, bytes;
        }

        internal static byte[] TryMapNpcTradeEquipment(Port port, byte[] bytes, bool toWire)
        {
            // Grow on distinct, validated receipts: the evil muncher can query many more
            // payments than the ordinary two-gun recipe. No per-peer buffer is reserved.
            CompatPickupWireMap map = port.Map;
            byte[] cached = port.Journal.Lookup(map, bytes, toWire);
            if (cached != null) return cached;

            byte[] source;
            byte[] projected = port.ProjectReceipt(bytes, toWire, out source);
            if (projected == null) return null;
            port.Journal.Remember(map, source, projected, toWire);
            return ReferenceEquals(source, projected) ? bytes : projected;
        }

        internal static bool QueueNpcTradeMessage(Port port, NpcTrade trade, NpcTradeCommand command, Guid payment, PeerHandle destination, byte type)
        {
            int buffered = 0;
            foreach (Outbound pending in port.Outgoing)
            {
                buffered += pending.bytes;
                if (pending.destination.Equals(destination) && pending.type == type && pending.operation == trade.id
                    && pending.command == command && pending.payment == payment) return false;
            }
            if (port.Outgoing.Count >= 64) return false;
            byte[] payload = NpcTradeWire.Payload(trade, payment, port.EquipmentProjection);
            if (buffered + payload.Length > 2 * NpcTradeCodec.MaxBytes) return false;
            port.Outgoing.Add(new Outbound { destination = destination, type = type, operation = trade.id,
                payment = payment, command = command, packets = NpcTradeWire.Encode(type, command, payload), bytes = payload.Length });
            return true;
        }

        internal static bool QueueNpcTradeRequest(Port port, NpcTrade trade, NpcTradeCommand command, Guid payment)
        {
            if (!port.IsClient) return false;
            string key = trade.id.ToString("N") + ":" + (byte)command + ":" + payment.ToString("N");
            float next;
            if (port.NextSend.TryGetValue(key, out next) && Time.unscaledTime < next) return false;
            if (!QueueNpcTradeMessage(port, trade, command, payment, port.ManualPeer, NpcTradeWire.Request)) return false;
            port.NextSend[key] = Time.unscaledTime + 1f;
            return true;
        }

        internal static void TickNpcTradeNetwork(Port port)
        {
            int budget = 4;
            while (budget-- > 0 && port.Outgoing.Count > 0)
            {
                Outbound next = port.Outgoing[0];
                // Every fragment is in the existing authenticated run envelope and the
                // reliable BULK lane. It never bypasses transport policy or packet budgets.
                port.Send(next.packets[next.index], next.destination);
                if (++next.index == next.packets.Count) port.Outgoing.RemoveAt(0);
            }
        }

        internal static float NpcServiceDistance(TalkDoerLite talk, Vector2 point)
        {
            if (talk.usesOverrideInteractionRegion)
                return BraveMathCollege.DistToRectangle(point, (Vector2)talk.transform.position + talk.overrideRegionOffset * 0.0625f,
                    talk.overrideRegionDimensions * 0.0625f);
            if (talk.specRigidbody != null && talk.specRigidbody.PrimaryPixelCollider != null)
                return BraveMathCollege.DistToRectangle(point, talk.specRigidbody.PrimaryPixelCollider.UnitBottomLeft,
                    talk.specRigidbody.PrimaryPixelCollider.UnitDimensions);
            if (talk.sprite == null) return float.PositiveInfinity;
            Bounds bounds = talk.sprite.GetBounds(); bounds.center += talk.sprite.transform.position;
            return BraveMathCollege.DistToRectangle(point, bounds.min, bounds.size);
        }

        internal static bool SameNpcRequestPayments(NpcTrade current, NpcTrade request, bool allowOneNew)
        {
            if (!NpcTradeCodec.SameIdentity(current, request)) return false;
            foreach (NpcTradePayment payment in current.payments)
            {
                NpcTradePayment supplied = request.Payment(payment.id);
                if (supplied == null && !payment.authorized && payment.local == NpcTradeLocalPayment.Cancelled) continue;
                if (supplied == null || supplied.inventoryIndex != payment.inventoryIndex
                    || !NpcTradeCodec.Same(supplied.equipment, payment.equipment)) return false;
            }
            int added = 0;
            foreach (NpcTradePayment payment in request.payments)
                if (current.Payment(payment.id) == null
                    && (payment.authorized || payment.local != NpcTradeLocalPayment.Cancelled)) added++;
            return added <= (allowOneNew ? 1 : 0);
        }

        internal static NpcTrade ProcessNpcTradeCommand(Port port, NpcTrade request, NpcTradeCommand command, Guid payment,
            Guid participant, int slot)
        {
            if (!port.PrepareHost() || participant == Guid.Empty || request.host != port.Participant
                || request.participant != participant || request.branch != port.Branch
                || request.epoch != port.Epoch || request.floor > port.HostFloor) return null;
            NpcTradeCodec.Validate(new List<NpcTrade> { request });
            NpcTrade current = port.Journal.Find(request.id);
            if (current != null && !SameNpcRequestPayments(current, request, command == NpcTradeCommand.Reserve)) return null;
            if (command == NpcTradeCommand.Query) return current == null ? null : NpcTradeCodec.Copy(current);
            if (command == NpcTradeCommand.Result && current != null && current.result != null)
            {
                // The result is already durable. A lost reply must not depend on the
                // one-shot service still existing, the original floor, or mutable host
                // inventory. This is a read-only replay, not permission to roll again.
                return request.proposedResult != null && NpcTradeCodec.Same(current.result, request.proposedResult)
                    && current.rewardX == request.rewardX && current.rewardY == request.rewardY
                    ? NpcTradeCodec.Copy(current) : null;
            }
            if (port.InventoryMismatch) return null;
            int expectedGeneration = port.Journal.Generation;
            List<NpcTrade> next = port.Journal.Snapshot();
            NpcTrade target = NpcTradeCodec.Find(next, request.id);
            if (command == NpcTradeCommand.Reserve)
            {
                NpcTradePayment ticket = request.Payment(payment);
                if (ticket == null || ticket.stage != NpcTradePaymentStage.Reserved
                    || ticket.local != NpcTradeLocalPayment.Waiting || request.floor != port.HostFloor
                    || request.result != null || request.proposedResult != null || request.claim != NpcTradeClaim.None) return null;
                if (target != null && target.Payment(payment) != null) return NpcTradeCodec.Copy(current);
                if (target != null && !NpcTradeCodec.CanAppendPayment(target)) return null;
                foreach (NpcTrade other in port.Journal)
                    if (other.id != request.id && other.service == request.service && other.floor == request.floor
                        && other.branch == request.branch && NpcTradeCodec.HoldsService(other)
                        && (other.participant == request.participant
                            || (request.kind != 2 && !other.reusable && other.result != null))) return null;
                // Bulk authority and realtime pose packets are separate lanes. A stale pose
                // is not a permanent refusal and must not strand a legitimate request nonce.
                if (!port.ReserveNative(request, ticket, slot)) throw new NpcTradeNativeNotReadyException();
                if (target == null)
                {
                    if (request.payments.Count != 1) return null;
                    target = NpcTradeCodec.Copy(request); target.Payment(payment).authorized = true; next.Add(target);
                }
                else
                {
                    target.payments.Add(new NpcTradePayment { id = ticket.id, inventoryIndex = ticket.inventoryIndex,
                        equipment = (byte[])ticket.equipment.Clone(), stage = NpcTradePaymentStage.Reserved,
                        local = NpcTradeLocalPayment.Waiting, authorized = true });
                }
            }
            else
            {
                NpcTradePayment cancellation = request.Payment(payment);
                if (command == NpcTradeCommand.Payment && cancellation != null && !cancellation.authorized
                    && cancellation.local == NpcTradeLocalPayment.Cancelled)
                {
                    if (target == null)
                    {
                        if (request.payments.Count != 1 || !NpcCheckpointTrades.HarmlessUnreserved(request)) return null;
                        target = NpcTradeCodec.Copy(request); target.Payment(payment).stage = NpcTradePaymentStage.Cancelled;
                        next.Add(target);
                    }
                    else if (target.Payment(payment) == null)
                        target.payments.Add(new NpcTradePayment { id = cancellation.id,
                            inventoryIndex = cancellation.inventoryIndex, equipment = (byte[])cancellation.equipment.Clone(),
                            stage = NpcTradePaymentStage.Cancelled, local = NpcTradeLocalPayment.Cancelled });
                }
                if (target == null) return null;
                if (command == NpcTradeCommand.Payment)
                {
                    NpcTradePayment supplied = request.Payment(payment);
                    if (supplied == null) return null;
                    NpcTradePaymentStage stage = supplied.local == NpcTradeLocalPayment.Paid ? NpcTradePaymentStage.Paid
                        : supplied.local == NpcTradeLocalPayment.Cancelled ? NpcTradePaymentStage.Cancelled
                        : supplied.local == NpcTradeLocalPayment.Uncertain ? NpcTradePaymentStage.Uncertain : 0;
                    if (stage == 0) return null;
                    if (target.result == null)
                    {
                        NpcTradePayment known = target.Payment(payment);
                        // A duplicate, late or contradictory receipt for a stage the authority
                        // already settled is a monotone refusal, not a corrupt ledger. Raising
                        // it as an exception would spend the bounded NPC diagnostic budget
                        // (src/EtgMultiplayerNpcInteraction.cs:80-84) on an expected
                        // retransmission, so a later real failure would leave no evidence.
                        if (known == null || !NpcTradeCodec.CanAdvancePayment(known.stage, stage)) return null;
                        NpcTradeCodec.MarkPayment(target, payment, stage);
                    }
                    else if (target.Payment(payment) == null || target.Payment(payment).stage != stage) return null;
                }
                else if (command == NpcTradeCommand.Result)
                {
                    if (request.proposedResult == null || request.floor != port.HostFloor || !port.ServiceExists(request)) return null;
                    if (!port.IsGun(request.proposedResult)
                        || (new Vector2(request.rewardX - request.x, request.rewardY - request.y)).sqrMagnitude > 144f) return null;
                    int id = target.pickupId > 0 ? target.pickupId : port.NextPickupId;
                    if (id <= 0 || id == int.MaxValue) return null;
                    NpcTradeCodec.CommitResult(target, id, request.proposedResult, request.rewardX, request.rewardY);
                }
                else if (command == NpcTradeCommand.Claim)
                {
                    if (target.result == null || request.pickupId != target.pickupId
                        || !NpcTradeCodec.Same(request.result, target.result)) return null;
                    if (target.claim == NpcTradeClaim.None)
                    {
                        if (target.floor != port.HostFloor || !port.InClaimReach(slot,
                            new Vector2(target.rewardX, target.rewardY))) return null;
                    }
                    NpcTradeCodec.CommitClaim(target, participant);
                }
                else if (command == NpcTradeCommand.Ack)
                {
                    if (request.localClaim != NpcTradeLocalClaim.Applied || request.pickupId != target.pickupId
                        || !NpcTradeCodec.Same(request.result, target.result)) return null;
                    NpcTradeCodec.Acknowledge(target, participant);
                }
                else return null;
            }
            NpcTradeCodec.Validate(next); // Capacity refusal is known before any host journal write.
            if (expectedGeneration != port.Journal.Generation || !port.Commit(next)) return null;
            port.ObservePickup(target.pickupId);
            return NpcTradeCodec.Copy(port.Journal.Find(target.id));
        }

        internal static void ProcessReceivedNpcTradeRequest(Port port, byte[] packet, PeerHandle source)
        {
            Peer connection;
            if (!port.Hosting || port.IsClient || !port.Started || !port.TryPeer(source, out connection)
                || connection.assignedSlot <= 0 || connection.participantId == Guid.Empty
                || port.Binding == 0 || port.Binding != connection.originBinding
                || connection.recoveryRequired || !port.GameplayAllowed) return;
            NpcTrade request = null;
            Guid payment = Guid.Empty;
            NpcTradeCommand command = 0;
            try
            {
                byte[] payload = port.Inbox.Accept(connection.participantId, port.Binding, packet,
                    Time.unscaledTime, out command);
                if (payload == null) return;
                request = NpcTradeWire.ReadPayload(payload, out payment, port.EquipmentProjection);
                NpcTrade reply = ProcessNpcTradeCommand(port, request, command, payment, connection.participantId, connection.assignedSlot);
                // A denial never says that an unknown native debit was refunded.
                QueueNpcTradeMessage(port, reply ?? request, reply == null ? NpcTradeCommand.Rejected : command,
                    payment, source, NpcTradeWire.Reply);
            }
            catch (Exception error)
            {
                bool deferred = error is NpcTradeNativeNotReadyException;
                if (!deferred) port.Report(error);
                // Malformed undecodable data has no trustworthy reply identity. Well-formed
                // commands which fail a state/capacity precondition get an explicit response.
                if (request != null)
                {
                    bool capacity = error is System.IO.InvalidDataException
                        && (error.Message == "NPC trade: journal capacity" || error.Message == "NPC trade: payment capacity"
                            || error.Message == "NPC trade: trade capacity");
                    QueueNpcTradeMessage(port, request, deferred ? NpcTradeCommand.Deferred
                        : capacity ? NpcTradeCommand.CapacityRefused : NpcTradeCommand.Rejected,
                        payment, source, NpcTradeWire.Reply);
                }
            }
        }

        internal static void ProcessReceivedNpcTradeReply(Port port, byte[] packet)
        {
            if (!port.IsClient || !port.Started) return;
            try
            {
                NpcTradeCommand command;
                Guid host = port.Host;
                byte[] payload = port.Inbox.Accept(host, port.Binding, packet, Time.unscaledTime, out command);
                if (payload == null) return;
                Guid payment; NpcTrade reply = NpcTradeWire.ReadPayload(payload, out payment, port.EquipmentProjection);
                if (reply.host != host || reply.participant != port.Participant || reply.branch != port.AuthorityBranch
                    || reply.epoch != port.Epoch || reply.floor > port.LocalFloor) return;
                int expectedGeneration = port.Journal.Generation;
                NpcTrade local = port.Journal.Find(reply.id);
                if (local == null || !NpcTradeCodec.SameIdentity(local, reply)
                    || (payment != Guid.Empty && (local.Payment(payment) == null
                        || (reply.Payment(payment) == null && (command != NpcTradeCommand.Query || local.Payment(payment).authorized))))) return;
                // No grant/cancel decision was committed. Keep the same waiting nonce and
                // action; its original context/deadline still controls the eventual resume.
                if (command == NpcTradeCommand.Deferred) return;
                if (command == NpcTradeCommand.Rejected || command == NpcTradeCommand.CapacityRefused)
                {
                    port.CancelUnentered(reply.id, payment);
                    NpcTradePayment refused = local.Payment(payment);
                    if (command == NpcTradeCommand.CapacityRefused && refused != null && !refused.authorized
                        && refused.local == NpcTradeLocalPayment.Cancelled)
                    {
                        // Capacity is monotone within this branch (no journal eviction). The
                        // host cannot accept a delayed reserve for this unentered nonce later.
                        refused.stage = NpcTradePaymentStage.Cancelled; port.Journal.RecordChange();
                        if (port.NextSend.Count > 0 && local.result == null && local.proposedResult == null)
                        {
                            bool cancelled = true;
                            foreach (NpcTradePayment item in local.payments)
                                if (item.stage != NpcTradePaymentStage.Cancelled) { cancelled = false; break; }
                            if (cancelled) ForgetRetries(port.NextSend, reply.id);
                        }
                    }
                    return;
                }
                if (!SameNpcRequestPayments(reply, local, true)) return;
                NpcTrade merged = NpcTradeCodec.Copy(reply);
                if (local.proposedResult != null)
                {
                    if (reply.result != null && (!NpcTradeCodec.Same(reply.result, local.proposedResult)
                        || reply.rewardX != local.rewardX || reply.rewardY != local.rewardY)) return;
                    merged.proposedResult = (byte[])local.proposedResult.Clone();
                    merged.rewardX = local.rewardX; merged.rewardY = local.rewardY;
                }
                NpcTradeStorageFlow.MergeLocalEvidence(merged, local);
                NpcTradeCodec.ValidateSuccessor(new List<NpcTrade> { local }, new List<NpcTrade> { merged });
                bool changed = merged.pickupId != local.pickupId || merged.claim != local.claim
                    || merged.localClaim != local.localClaim || merged.rewardX != local.rewardX || merged.rewardY != local.rewardY
                    || (merged.result == null) != (local.result == null)
                    || (merged.proposedResult == null) != (local.proposedResult == null)
                    || merged.payments.Count != local.payments.Count;
                foreach (NpcTradePayment ticket in merged.payments)
                {
                    NpcTradePayment previous = local.Payment(ticket.id);
                    if (previous == null || ticket.stage != previous.stage || ticket.local != previous.local
                        || ticket.authorized != previous.authorized) changed = true;
                }
                if (changed)
                {
                    List<NpcTrade> next = port.Journal.Snapshot();
                    next.RemoveAll(delegate(NpcTrade value) { return value.id == merged.id; }); next.Add(merged);
                    if (!port.Journal.TryPublish(expectedGeneration, next)) return;
                }
                port.ApplyAdmission(reply.id, payment, command, merged);
                port.PersistLocal();
                if (port.NextSend.Count > 0)
                {
                    bool terminal = merged.localClaim == NpcTradeLocalClaim.Applied && merged.claim == NpcTradeClaim.Acknowledged;
                    if (!terminal && merged.result == null && merged.proposedResult == null)
                    {
                        terminal = true;
                        foreach (NpcTradePayment item in merged.payments)
                            if (item.stage != NpcTradePaymentStage.Cancelled) { terminal = false; break; }
                    }
                    if (terminal) ForgetRetries(port.NextSend, merged.id);
                }
            }
            catch (Exception error) { port.Report(error); }
        }

        private static void ForgetRetries(Dictionary<string, float> nextSend, Guid operation)
        {
            string prefix = operation.ToString("N") + ":";
            List<string> stale = null;
            foreach (string key in nextSend.Keys)
                if (key.StartsWith(prefix, StringComparison.Ordinal))
                    (stale ?? (stale = new List<string>())).Add(key);
            if (stale != null) foreach (string key in stale) nextSend.Remove(key);
        }
    }
}
