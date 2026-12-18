using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Dungeonator;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using HarmonyLib;
using UnityEngine;

using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;
using ActiveItemAnswer = EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemAnswer;
using CheeseWheelLease = EtgMultiplayer.EtgMultiplayerPlugin.CheeseWheelLease;
using PendingActiveItemRequest = EtgMultiplayer.EtgMultiplayerPlugin.PendingActiveItemRequest;
using V = EtgMultiplayer.EtgMultiplayerPlugin.AuthorityValues;

namespace EtgMultiplayer
{
    internal static class ActiveItemAuthorityFlow
    {
        internal static long ActiveItemRateKey(int slot, int itemId, byte profile)
        {
            return ((long)slot << 40) | ((long)(uint)itemId << 8) | profile;
        }

        internal static void ClearActiveItemSlotReceipts(EtgMultiplayerPlugin host, int slot)
        {
            host.AuthorityState.activeItemAckPackets.Remove(slot);
            host.AuthorityState.activeItemAckOrder.Remove(slot);
            for (int index = host.AuthorityState.activeItemHealAppliedKeys.Count - 1; index >= 0; index--)
                if ((int)(host.AuthorityState.activeItemHealAppliedKeys[index] >> 32) == slot) host.AuthorityState.activeItemHealAppliedKeys.RemoveAt(index);
            for (int index = host.AuthorityState.activeItemEscapeAppliedKeys.Count - 1; index >= 0; index--)
                if ((int)(host.AuthorityState.activeItemEscapeAppliedKeys[index] >> 32) == slot) host.AuthorityState.activeItemEscapeAppliedKeys.RemoveAt(index);
            for (int index = host.AuthorityState.activeItemRopeAppliedKeys.Count - 1; index >= 0; index--)
                if ((int)(host.AuthorityState.activeItemRopeAppliedKeys[index] >> 32) == slot) host.AuthorityState.activeItemRopeAppliedKeys.RemoveAt(index);
            host.AuthorityClearFlash(slot);
        }

        internal static bool IsAnyManagedActiveItem(EtgMultiplayerPlugin host, PlayerItem item)
        {
            if (item == null) return false;
            return host.AuthorityIsManagedActiveProfile(item, V.ActiveProfileRevive)
                || host.AuthorityIsManagedActiveProfile(item, V.ActiveProfileDrill)
                || host.AuthorityIsManagedActiveProfile(item, V.ActiveProfileStrike)
                || host.AuthorityIsManagedActiveProfile(item, V.ActiveProfileGoopCircle)
                || host.AuthorityIsManagedActiveProfile(item, V.ActiveProfileGoopLine)
                || host.AuthorityIsManagedActiveProfile(item, V.ActiveProfileRadialControl)
                || host.AuthorityIsManagedActiveProfile(item, PendingActiveItemRequest.RoomTarget)
                || host.AuthorityIsManagedActiveProfile(item, V.ActiveProfileShield)
                || host.AuthorityIsManagedActiveProfile(item, V.ActiveProfileHeal)
                || host.AuthorityIsManagedActiveProfile(item, V.ActiveProfileEscape)
                || host.AuthorityIsManagedActiveProfile(item, V.ActiveProfileSummon)
                || host.AuthorityIsManagedActiveProfile(item, V.ActiveProfileRoomObject)
                || host.AuthorityIsManagedActiveProfile(item, V.ActiveProfileCorpseBlast)
                || host.AuthorityIsManagedActiveProfile(item, V.ActiveProfileEscapeRope)
                || host.AuthorityIsManagedActiveProfile(item, V.ActiveProfileCheeseWheel);
        }

        internal static void ClearActiveItemNextAllowedForSlot(EtgMultiplayerPlugin host, int slot)
        {
            if (host.AuthorityState.activeItemNextAllowed.Count == 0) return;
            host.AuthorityState.activeItemRateKeyScratch.Clear();
            foreach (KeyValuePair<long, float> entry in host.AuthorityState.activeItemNextAllowed)
            {
                if ((int)(entry.Key >> 40) == slot)
                    host.AuthorityState.activeItemRateKeyScratch.Add(entry.Key);
            }
            for (int i = 0; i < host.AuthorityState.activeItemRateKeyScratch.Count; i++)
                host.AuthorityState.activeItemNextAllowed.Remove(host.AuthorityState.activeItemRateKeyScratch[i]);
            host.AuthorityState.activeItemRateKeyScratch.Clear();
        }

        internal static void RetireActiveItemAnswersForRebind(EtgMultiplayerPlugin host, int slot, Guid incarnation)
        {
            Guid bound;
            if (incarnation == Guid.Empty || (host.AuthorityState.activeItemAnswerIncarnation.TryGetValue(slot, out bound) && bound != incarnation))
            {
                if (host.AuthorityState.activeItemAnswerIncarnation.TryGetValue(slot, out bound))
                {
                    host.AuthorityState.activeItemAnswerIncarnation.Remove(slot);
                    host.AuthorityState.activeItemAnswers.Remove(bound);
                    host.AuthorityState.activeItemAnswerOrder.Remove(bound);
                }
                host.AuthorityState.activeItemWatermarks.Remove(slot);
                host.AuthorityState.activeItemRetiredBits.Remove(slot);
                host.AuthorityState.activeItemShieldUntil.Remove(slot);
                host.AuthorityRetireCheeseWheelSlot(slot);
                ClearActiveItemSlotReceipts(host, slot);
                ClearActiveItemNextAllowedForSlot(host, slot);
                host.AuthorityState.activeItemAnswerSlotRebinds++;
                host.AuthorityLogBoth("Active-item answer cache rebound: slot " + slot
                    + " changed connection, the previous incarnation's answers and watermark are dropped");
            }
        }

        // The answer table of one connection incarnation, rebound whenever a slot changes hands.
        internal static Dictionary<uint, ActiveItemAnswer> ActiveItemAnswerTable(EtgMultiplayerPlugin host, int slot, Guid incarnation)
        {
            RetireActiveItemAnswersForRebind(host, slot, incarnation);
            host.AuthorityState.activeItemAnswerIncarnation[slot] = incarnation;
            Dictionary<uint, ActiveItemAnswer> table;
            if (!host.AuthorityState.activeItemAnswers.TryGetValue(incarnation, out table))
            {
                table = new Dictionary<uint, ActiveItemAnswer>();
                host.AuthorityState.activeItemAnswers[incarnation] = table;
            }
            return table;
        }

        // The admission decision happens *before* anything is resolved or executed: a full record refuses
        // the new activation (with a `Deferred` answer, so nothing is claimed and nothing is lost) instead
        // of executing an effect whose result it could not then stand behind.  Only records the initiator
        // confirmed may be reclaimed - an unconfirmed result never disappears to make room.
        internal static bool EnsureActiveItemAnswerRoom(EtgMultiplayerPlugin host, Guid incarnation, Dictionary<uint, ActiveItemAnswer> table)
        {
            if (table.Count < V.ActiveItemAnswerCapacityPerSlot) return true;
            // Only a result some consumer has actually confirmed may be reclaimed.  The oldest ordinal is
            // the oldest result: ordinals only ever grow for one connection, and a slot that changed
            // hands starts a table of its own, so the smallest ordinal present is the right victim.
            uint victim = 0;
            bool found = false;
            foreach (KeyValuePair<uint, ActiveItemAnswer> pair in table)
            {
                if (!pair.Value.confirmed || pair.Value.escapeWorldPending) continue;
                if (found && pair.Key >= victim) continue;
                victim = pair.Key;
                found = true;
            }
            if (!found) return false;
            table.Remove(victim);
            PruneActiveItemAnswerOrder(host, incarnation, table);
            host.AuthorityState.activeItemAnswerEvicted++;
            host.AuthorityLogBoth("Active-item answer record reclaimed: ordinal " + victim
                + " was confirmed by its initiator");
            return true;
        }

        // A confirmed victim need not be at the head: keep unresolved older ordinals in order.
        internal static void PruneActiveItemAnswerOrder(EtgMultiplayerPlugin host, Guid incarnation, Dictionary<uint, ActiveItemAnswer> table)
        {
            Queue<uint> order;
            if (!host.AuthorityState.activeItemAnswerOrder.TryGetValue(incarnation, out order)) return;
            for (int left = order.Count; left > 0; left--)
            {
                uint ordinal = order.Dequeue();
                if (table.ContainsKey(ordinal)) order.Enqueue(ordinal);
            }
        }

        // One fair sweep for the entire host, never one quota per owner or per incoming request.
        // Keep stable positions even when some answers are not due. A partial fan-out resumes
        // before the next answer, so the last recipient cannot starve at low frame rates.
        internal static void ResendUnconfirmedActiveItemAnswers(EtgMultiplayerPlugin host, float now)
        {
            host.AuthorityState.activeItemResendScratch.Clear();
            foreach (Dictionary<uint, ActiveItemAnswer> table in host.AuthorityState.activeItemAnswers.Values)
                foreach (KeyValuePair<uint, ActiveItemAnswer> pair in table)
                    host.AuthorityState.activeItemResendScratch.Add(pair);
            for (int left = host.AuthorityState.activeItemResendScratch.Count; left > 0 && host.AuthorityState.activeItemResendsLeft.HasRoom; left--)
            {
                int index = host.AuthorityState.activeItemResendTrace.ResendIndex(host.AuthorityState.activeItemResendScratch.Count);
                KeyValuePair<uint, ActiveItemAnswer> pair = host.AuthorityState.activeItemResendScratch[index];
                ActiveItemAnswer entry = pair.Value;
                if (!entry.confirmed && entry.packet != null && now >= entry.nextResendAt)
                {
                    ActiveItemAnswer.Delivery delivery = SendActiveItemAnswerToConsumers(host, entry, pair.Key, true);
                    if (delivery.sent != 0)
                    {
                        host.AuthorityState.activeItemAnswerResends += delivery.sent;
                        if (host.AuthorityVerboseLogs) host.AuthorityLogBoth("Active-item unconfirmed answer re-sent: ordinal " + pair.Key);
                    }
                    if (!delivery.complete) break;
                    entry.nextResendAt = now + V.ActiveItemAnswerResendInterval;
                }
                host.AuthorityState.activeItemResendTrace.AdvancePastAnswer();
            }
            host.AuthorityState.activeItemResendScratch.Clear();
        }

        internal static bool TryPeerBySlot(EtgMultiplayerPlugin host, int slot, out Peer peer)
        {
            peer = null;
            if (slot <= 0) return false;
            foreach (KeyValuePair<PeerHandle, Peer> pair in host.AuthorityPeers)
            {
                if (pair.Value != null && pair.Value.assignedSlot == slot) { peer = pair.Value; return true; }
            }
            return false;
        }

        // One recorded outcome is delivered to every consumer that has not confirmed it yet.  A per-peer
        // send is what makes a refused delivery recoverable: the refusal is counted, the record stays
        // alive, and the slow re-send comes back to exactly the consumers that are still missing it.
        internal static ActiveItemAnswer.Delivery SendActiveItemAnswerToConsumers(EtgMultiplayerPlugin host, ActiveItemAnswer entry, uint ordinal,
            bool retry = false, bool ownerOnly = false)
        {
            ActiveItemAnswer.Delivery delivery = new ActiveItemAnswer.Delivery();
            int resume = retry && !ownerOnly ? entry.resumeAtPeer : 0;
            int index = 0;
            foreach (KeyValuePair<PeerHandle, Peer> pair in host.AuthorityPeers)
            {
                if (index++ < resume) continue;
                Peer peer = pair.Value;
                if (peer == null || peer.assignedSlot <= 0) continue;
                if (!entry.consumers.Contains(peer.assignedSlot)) continue;
                if (entry.acked.Contains(peer.assignedSlot)) continue;
                // Delivery is bound to the identity that was recorded as this seat's consumer: a slot that
                // now runs a different process must not receive the previous process's result at all.
                Guid boundConsumer;
                if (entry.consumerIncarnations.TryGetValue(peer.assignedSlot, out boundConsumer)
                    && peer.incarnationId != boundConsumer)
                {
                    host.AuthorityState.activeItemAnswerStaleIdentity++;
                    if (!retry) host.AuthorityLogBoth("Active-item answer for ordinal " + ordinal + " is not delivered to slot "
                        + peer.assignedSlot + ": a different process holds that seat now");
                    continue;
                }
                // A direct duplicate is answered only to its owner. Other consumers recover on tick.
                if ((entry.unknown || ownerOnly) && peer.assignedSlot != entry.ownerSlot) continue;
                if (retry)
                {
                    // Charge before transport, including WouldBlock. A direct replay must
                    // not suppress other consumers when the scheduled sweep reaches it.
                    ActiveItemAnswer.ResendBudget.Charge charge = host.AuthorityState.activeItemResendsLeft.Spend(entry, peer.assignedSlot, ownerOnly);
                    if (charge == ActiveItemAnswer.ResendBudget.Charge.Duplicate) continue;
                    if (charge == ActiveItemAnswer.ResendBudget.Charge.Full)
                    {
                        if (!ownerOnly) entry.resumeAtPeer = index - 1;
                        return delivery;
                    }
                }
                delivery.attempts++;
                SendResult sent = host.AuthorityTrySendWorldPacketToPeer(entry.packet, pair.Key);
                if (sent == SendResult.Sent || sent == SendResult.BufferConsumed)
                {
                    delivery.sent++;
                    continue;
                }
                host.AuthorityState.activeItemAnswerWouldBlock++;
                if (!retry || host.AuthorityVerboseLogs) host.AuthorityLogBoth("Active-item answer for ordinal " + ordinal + " was refused by the transport for slot "
                    + peer.assignedSlot + " (" + sent + "); the record is kept and re-sent");
            }
            if (!ownerOnly) entry.resumeAtPeer = 0;
            delivery.complete = true;
            if (ownerOnly && delivery.sent != 0)
            {
                if (entry.unknown)
                {
                    host.AuthorityState.activeItemUseUnprovenReplay++;
                    host.AuthorityState.activeItemUseIndeterminate++;
                    host.AuthorityState.activeItemResendTrace.RecordIndeterminateReplay(ordinal, entry.ownerSlot);
                    host.AuthorityLogBoth("Active-item retransmission of ordinal " + ordinal + " on slot "
                        + entry.ownerSlot + " is answered as indeterminate");
                }
                else
                {
                    host.AuthorityState.activeItemUseDuplicates++;
                    host.AuthorityState.activeItemUseReplays++;
                    host.AuthorityState.activeItemResendTrace.RecordReplay(ordinal, entry.ownerSlot, entry.result,
                        entry.reason, entry.itemId, entry.profile);
                    host.AuthorityLogBoth("Active-item retransmission replayed from the recorded answer: "
                        + host.AuthorityState.activeItemUseLastReplay);
                }
            }
            return delivery;
        }

        // A profile whose meaning includes a local half on processes other than the initiator.  The
        // strike's presentation is the reason this is not just the heal: `HandleActiveItemUsed` builds the
        // explosion effect on *every* receiver, so a filtered delivery that only reached the initiator
        // would drop a player-visible effect that used to arrive by broadcast.
        internal static bool ActiveProfileHasSharedHalf(byte profile)
        {
            return profile == V.ActiveProfileHeal || profile == V.ActiveProfileStrike;
        }

        // Read-only view of the real session roster (`participants`, keyed by participant identity): an
        // explicit `ReleaseDepartedSeat` removes the entry, while a peer that merely times out keeps its
        // seat until the session ends.  This is what tells "temporarily disconnected" apart from
        // "departed", instead of treating every missing peer as gone.
        internal static bool ParticipantStillHoldsSlot(EtgMultiplayerPlugin host, int slot)
        {
            foreach (Peer seat in host.AuthorityParticipants)
            {
                if (seat != null && seat.assignedSlot == slot) return true;
            }
            return false;
        }

        // A result is settled once every consumer that still exists has confirmed it: the initiator's own
        // receipt is not enough while another authenticated process still has to apply the shared half.
        // A consumer is retired only when its slot is provably a different process now (its connection
        // incarnation changed); a consumer that is merely missing from the peer map for the moment keeps
        // its requirement, so a temporary disconnect is recovered instead of silently releasing the
        // result.  Unknown outcomes have no shared half, so the initiator's terminal receipt releases them.
        internal static bool IsActiveItemAnswerSettled(EtgMultiplayerPlugin host, ActiveItemAnswer entry)
        {
            if (entry.unknown) return entry.unknownAcked;
            if (!entry.ownerAcked) return false;
            foreach (int slot in entry.consumers)
            {
                if (entry.acked.Contains(slot)) continue;
                Peer peer;
                Guid bound;
                bool boundIdentity = entry.consumerIncarnations.TryGetValue(slot, out bound);
                if (TryPeerBySlot(host, slot, out peer))
                {
                    // A slot that provably runs a different process now does not inherit the old effect.
                    if (boundIdentity && peer.incarnationId != bound) continue;
                    return false;
                }
                // No live connection for that seat: still a participant (a timed-out peer keeps its seat)
                // means the result has to stay open for it; only a released seat retires the consumer.
                if (ParticipantStillHoldsSlot(host, slot)) return false;
            }
            return true;
        }

        // Record the outcome of one activation.  The first recorded outcome of an ordinal is the truth
        // and is never replaced: a later packet that reuses the ordinal cannot rewrite what was
        // answered.  `unknown` records an outcome the authority cannot stand behind (its effect threw
        // after possibly doing part of its work): it is remembered so a retransmission is not executed
        // a second time, and it is answered with the terminal `Indeterminate` rejection, never with a
        // claim the authority cannot support.
        internal static void RememberActiveItemAnswer(EtgMultiplayerPlugin host, int slot, Guid incarnation, int itemId, uint ordinal,
            byte profile, byte flags, Vector2 requestPoint, Vector2 answerPoint, byte result, byte reason,
            bool unknown, byte detail = 0)
        {
            Dictionary<uint, ActiveItemAnswer> table = ActiveItemAnswerTable(host, slot, incarnation);
            if (table.ContainsKey(ordinal) || table.Count >= V.ActiveItemAnswerCapacityPerSlot) return;
            ActiveItemAnswer answer = new ActiveItemAnswer();
            answer.nextResendAt = Time.unscaledTime + V.ActiveItemAnswerResendInterval;
            answer.unknown = unknown;
            answer.result = result;
            answer.reason = reason;
            answer.itemId = itemId;
            answer.profile = profile;
            answer.flags = flags;
            answer.requestPoint = requestPoint;
            answer.appliedPoint = answerPoint;
            answer.ownerSlot = slot;
            answer.generation = host.AuthorityState.activeItemAnswerGeneration;
            // An unknown outcome is recorded with the terminal `Indeterminate` bytes, so a retransmission
            // replays exactly what was sent the first time instead of a claim the authority cannot back.
            answer.packet = host.AuthorityBuildActiveItemUsedPacket(slot, itemId, ordinal, profile, answerPoint,
                unknown ? V.ActiveItemResultRejected : result,
                unknown ? V.ActiveItemReasonIndeterminate : reason);
            if (answer.packet == null) return;
            if (profile == V.ActiveProfileGoopLine || profile == V.ActiveProfileRadialControl)
                answer.packet[27] = detail;
            // Late receipts are reconstructed from the result. Even terminal unknowns
            // need the original flags (including corpse synergies) to match the record.
            answer.packet[V.ActiveItemRequestFlagsOffset] = flags;
            if (!unknown && result == V.ActiveItemResultExecuted)
            {
                if (profile == V.ActiveProfileEscape)
                {
                    answer.packet[27] = host.AuthorityPendingTeleporterResult;
                    answer.escapeWorldPending = (host.AuthorityPendingTeleporterResult & V.TeleporterDestinationMask) == V.TeleporterRoom;
                }
            }
            // Every authenticated process that has to apply the shared half of this result.  A profile
            // that reaches other processes has a local half on *every* process: the heal applies to each
            // body (6), and the strike's explosion presentation is built locally by every receiver (1).
            // For the profiles whose effect is replicated as world state instead (8/9) or that only move
            // their own initiator (7/10) the initiator's receipt is the whole contract, and a consumer
            // that will never apply anything must not keep a record alive.
            foreach (KeyValuePair<PeerHandle, Peer> pair in host.AuthorityPeers)
            {
                Peer peer = pair.Value;
                if (peer == null || peer.assignedSlot <= 0) continue;
                if (peer.assignedSlot != slot
                    && (unknown || result != V.ActiveItemResultExecuted || !ActiveProfileHasSharedHalf(profile))) continue;
                answer.consumers.Add(peer.assignedSlot);
                answer.consumerIncarnations[peer.assignedSlot] = peer.incarnationId;
            }
            // The initiator is always a consumer, even if the peer map has no live entry for it right now.
            answer.consumers.Add(slot);
            if (slot == 0 && profile == V.ActiveProfileHeal)
            {
                answer.ownerAcked = true;
                answer.acked.Add(slot);
            }
            table[ordinal] = answer;
            // A definite rejection is terminal even after its confirmed answer is reclaimed.
            // Keep the rejection retired without treating unseen lower ordinals as executed.
            if (!unknown && result == V.ActiveItemResultRejected
                && reason >= V.ActiveItemReasonUnknownItem && reason <= V.ActiveItemReasonProfile)
                host.AuthorityMarkActiveItemRetired(slot, ordinal);
            Queue<uint> order;
            if (!host.AuthorityState.activeItemAnswerOrder.TryGetValue(incarnation, out order))
            {
                order = new Queue<uint>(V.ActiveItemAnswerCapacityPerSlot);
                host.AuthorityState.activeItemAnswerOrder[incarnation] = order;
            }
            order.Enqueue(ordinal);
        }

        // Answer an activation: record the exact bytes first, then hand them to the tracked consumers.
        internal static void AnswerActiveItemUse(EtgMultiplayerPlugin host, int slot, Guid incarnation, int itemId, uint ordinal, byte profile,
            byte flags, Vector2 requestPoint, Vector2 applied, byte result, byte reason)
        {
            AnswerActiveItemUse(host, slot, incarnation, itemId, ordinal, profile, flags, requestPoint, 0,
                applied, result, reason);
        }

        internal static void AnswerActiveItemUse(EtgMultiplayerPlugin host, int slot, Guid incarnation, int itemId, uint ordinal, byte profile,
            byte flags, Vector2 requestPoint, byte detail, Vector2 applied, byte result, byte reason)
        {
            RememberActiveItemAnswer(host, slot, incarnation, itemId, ordinal, profile, flags, requestPoint,
                applied, result, reason, false, detail);
            Dictionary<uint, ActiveItemAnswer> table = ActiveItemAnswerTable(host, slot, incarnation);
            ActiveItemAnswer entry;
            if (table.TryGetValue(ordinal, out entry)) SendActiveItemAnswerToConsumers(host, entry, ordinal);
        }

        // The two answers that carry no outcome at all: `Deferred` (not admitted yet - keep the pending)
        // and `Indeterminate` (the authority cannot stand behind what happened - terminal, no refund, no
        // replay).  Neither is ever recorded as a result, and neither claims the world changed.
        internal static void AnswerActiveItemDeferred(EtgMultiplayerPlugin host, Peer connection, int itemId, uint ordinal, byte profile,
            Vector2 requestPoint)
        {
            host.AuthoritySendActiveItemUsed(connection, itemId, ordinal, profile, requestPoint,
                V.ActiveItemResultRejected, V.ActiveItemReasonDeferred);
        }

        internal static void AnswerActiveItemIndeterminate(EtgMultiplayerPlugin host, Peer connection, int itemId, uint ordinal, byte profile,
            Vector2 requestPoint)
        {
            host.AuthoritySendActiveItemUsed(connection, itemId, ordinal, profile, requestPoint,
                V.ActiveItemResultRejected, V.ActiveItemReasonIndeterminate);
        }

        internal static void HandleActiveItemUse(EtgMultiplayerPlugin host, byte[] packet, PeerHandle source)
        {
            if (host.AuthorityIsClient || !host.AuthorityHosting || !host.AuthoritySessionStarted || packet == null
                || packet.Length != V.ActiveItemUseDatagramSize) return;
            Peer connection;
            if (!host.AuthorityPeers.TryGetValue(source, out connection) || connection == null
                || connection.assignedSlot <= 0 || connection.assignedSlot > V.MaxPeers) return;
            // Validate before receipts, lease ends or answer admission can change state.
            if (packet[4] != V.MsgActiveItemUse || packet[7] != V.ProtocolRevision
                || packet[5] != connection.assignedSlot || BitConverter.ToUInt32(packet, 12) == 0
                || !host.AuthorityIsFinite(BitConverter.ToSingle(packet, 16)) || !host.AuthorityIsFinite(BitConverter.ToSingle(packet, 20)))
            {
                host.AuthorityState.activeUseLedger.RecordInvalidUse();
                return;
            }
            PlayerItem item = host.AuthorityReadActiveItem(BitConverter.ToInt32(packet, 8));
            if (item == null) { host.AuthorityState.activeUseLedger.RecordInvalidUse(); return; }
            int itemId = item.PickupObjectId;
            uint ordinal = BitConverter.ToUInt32(packet, 12);
            Vector2 point = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            byte profile = packet[V.ActiveItemProfileOffset];
            // 发起端对"自己身上有没有这两个协同"的结论（只有 profile 11 读它，见
            // `ActiveItemRequestFlagsOffset`）。
            byte requestFlags = packet[V.ActiveItemRequestFlagsOffset];
            byte detail = profile == V.ActiveProfileGoopLine ? packet[27] : (byte)0;
            // The initiator's receipt for one result.  It reuses the accepted ordinal and this opcode, so
            // it only confirms that result - nothing is resolved or executed here.
            if ((requestFlags & V.ActiveItemRequestFlagsReceipt) != 0)
            {
                host.AuthorityHandleActiveItemAnswerConfirmation(connection, packet, itemId, ordinal, point, profile,
                    requestFlags);
                return;
            }
            // A retransmission is answered from the outcome actually recorded for this activation - the
            // authority's applied result, byte for byte - and never runs the effect again.  The
            // watermark is consulted only to recognise an ordinal this authority has no record of: it
            // proves an ordinal was reached, not that it ran, and it carries no point at all, so such a
            // request is answered with nothing rather than with a claim the authority cannot support.
            Dictionary<uint, ActiveItemAnswer> answers = ActiveItemAnswerTable(host, connection.assignedSlot,
                connection.incarnationId);
            if (host.AuthorityHandleActiveItemShieldEndRequest(connection.assignedSlot, source, item, ordinal,
                profile, requestFlags, point)) return;
            if (host.AuthorityHandleActiveItemCheeseEndRequest(connection.assignedSlot, source, item, ordinal,
                profile, requestFlags, point)) return;
            ActiveItemAnswer recorded;
            if (answers.TryGetValue(ordinal, out recorded) && recorded.generation != host.AuthorityState.activeItemAnswerGeneration)
            {
                // A record of a previous world generation is not a record of this one.
                answers.Remove(ordinal);
                PruneActiveItemAnswerOrder(host, connection.incarnationId, answers);
                recorded = null;
            }
            if (recorded != null)
            {
                if (!recorded.unknown && (recorded.itemId != itemId || recorded.profile != profile
                    || recorded.flags != requestFlags
                    || (profile == V.ActiveProfileGoopLine && recorded.packet[27] != detail)
                    || recorded.requestPoint.x != point.x || recorded.requestPoint.y != point.y))
                {
                    // The same ordinal with a different activation is a contradiction, not a
                    // retransmission: answering it with the recorded result would hand the initiator a
                    // result of something it never asked for.  It is deferred instead, so the initiator's
                    // legal pending keeps retrying its own unchanged request and converges on the record.
                    host.AuthorityState.activeItemUseConflicts++;
                    host.AuthorityState.activeItemResendTrace.RecordConflict(ordinal, connection.assignedSlot);
                    host.AuthorityLogBoth("Active-item ordinal " + ordinal + " on slot " + connection.assignedSlot
                        + " contradicts the recorded activation; deferred instead of answered");
                    AnswerActiveItemDeferred(host, connection, itemId, ordinal, profile, point);
                    return;
                }
                SendActiveItemAnswerToConsumers(host, recorded, ordinal, true, true);
                return;
            }
            uint watermark;
            if (host.AuthorityState.activeItemWatermarks.TryGetValue(connection.assignedSlot, out watermark) && ordinal <= watermark
                && (ActiveEffectRetirementRules.IsOutside(watermark - ordinal)
                    || ActiveEffectRetirementRules.IsMarked(host.AuthorityState.activeItemRetiredBits[connection.assignedSlot], watermark - ordinal)))
            {
                host.AuthorityState.activeItemUseUnprovenReplay++;
                host.AuthorityState.activeItemResendTrace.RecordUnprovenReplay(ordinal, connection.assignedSlot);
                host.AuthorityLogBoth("Active-item retransmission of ordinal " + ordinal + " on slot "
                    + connection.assignedSlot + " is retired or outside the retirement window with no recorded outcome;"
                    + " it is neither executed nor answered as executed");
                return;
            }
            // Admission: the answer slot is reserved before any part of the activation is resolved (the
            // escape pick consumes randomness) or executed.  A record full of unconfirmed results defers
            // the activation instead of running an effect whose result could not be stood behind, and the
            // authority slow-resends those unconfirmed answers so their initiators can confirm them.
            if (!EnsureActiveItemAnswerRoom(host, connection.incarnationId, answers))
            {
                host.AuthorityState.activeItemUseDeferred++;
                host.AuthorityState.activeItemResendTrace.RecordDeferredFull(ordinal, connection.assignedSlot);
                host.AuthorityLogBoth("Active-item activation deferred: the answer record of slot "
                    + connection.assignedSlot + " is full of unconfirmed results");
                AnswerActiveItemDeferred(host, connection, itemId, ordinal, profile, point);
                return;
            }
            // The item has to exist in this build and really have the capability this profile is
            // about; the numbers come from this process's own database, never from the wire.
            if (!host.AuthorityIsManagedActiveProfile(item, profile))
            {
                host.AuthorityState.activeItemUseRejected++;
                RejectActiveItemUse(host, connection, itemId, ordinal, profile, requestFlags, point, V.ActiveItemReasonProfile,
                    "item does not provide profile " + profile + " in this build", detail);
                return;
            }
            CheeseWheelLease lease;
            if (profile == V.ActiveProfileCheeseWheel && host.AuthorityState.cheeseWheelLeases.TryGetValue(connection.assignedSlot, out lease)
                && lease.sessionEpoch == host.AuthoritySessionEpoch && (ordinal <= lease.endedThrough || ordinal <= lease.ordinal))
            {
                host.AuthorityState.activeItemUseRejected++;
                RejectActiveItemUse(host, connection, itemId, ordinal, profile, requestFlags, point, V.ActiveItemReasonBusy,
                    "cheese wheel already ended or superseded");
                return;
            }
            // The reported point has to be a place this item could really reach from where its user
            // actually is: the reach is the item's own, and the position is the one the session
            // already replicates for that peer.
            Vector2 origin;
            if (!host.AuthorityTryCoopPosition(connection.assignedSlot, out origin))
            {
                host.AuthorityState.activeItemUseRejected++;
                RejectActiveItemUse(host, connection, itemId, ordinal, profile, requestFlags, point, V.ActiveItemReasonAbsentUser,
                    "the initiator has no replicated position", detail);
                return;
            }
            float reach = ActiveItemReach(host, item, profile);
            float distance = (point - origin).magnitude;
            // A negative reach means this profile is slot-scoped and the reported point is not part of
            // its meaning: the shield is centred on the owner's own body, so the window is what matters
            // (the host's replicated pose can legitimately lag a teleport by more than the body's width,
            // measured as "profile=5 item=447 ordinal=5 reason=2 [distance=25 reach=2]").
            if (reach >= 0f && distance > reach)
            {
                host.AuthorityState.activeItemUseRejected++;
                RejectActiveItemUse(host, connection, itemId, ordinal, profile, requestFlags, point, V.ActiveItemReasonRange,
                    "distance=" + distance + " reach=" + reach, detail);
                return;
            }
            Vector2 effectPoint = point;
            if (profile == V.ActiveProfileGoopLine
                && !PendingActiveItemRequest.ResolveLineAim(requestFlags, detail, point, origin, out effectPoint))
            {
                host.AuthorityState.activeItemUseRejected++;
                RejectActiveItemUse(host, connection, itemId, ordinal, profile, requestFlags, point,
                    V.ActiveItemReasonRange, "invalid line aim", detail);
                return;
            }
            if (profile == V.ActiveProfileDrill)
            {
                host.AuthorityClearDrillChest();
                RoomHandler room = host.AuthorityDrillRoom(connection.assignedSlot);
                if (host.AuthorityDrillRunning(room))
                {
                    RejectActiveItemUse(host, connection, itemId, ordinal, profile, requestFlags, point,
                        V.ActiveItemReasonBusy, "the source room already has its shared drill battle");
                    return;
                }
                if (room != null && !room.CompletelyPreventLeaving && !room.area.PrototypeLostWoodsRoom)
                    foreach (IPlayerInteractable interactable in room.GetRoomInteractables())
                    {
                        Chest chest = interactable as Chest;
                        if (chest == null || chest.transform.position.XY() != point || !chest.IsLocked
                            || chest.IsLockBroken || chest.IsMimic) continue;
                        float maximum = chest.GetOverrideMaxDistance();
                        if (chest.GetDistanceToPoint(origin) < (maximum > 0f ? maximum : 1f))
                            host.AuthoritySelectDrillChest(chest);
                        break;
                    }
                if (host.AuthorityDrillChest == null)
                {
                    RejectActiveItemUse(host, connection, itemId, ordinal, profile, requestFlags, point,
                        V.ActiveItemReasonProfile, "the original drill chest/range/room rule refused the request");
                    return;
                }
            }
            // Profile 7 needs its destination resolved *before* the use is accepted: picking it
            // consumes randomness, so it happens once, and an unresolvable destination is a rejection
            // (never an accepted use that does nothing).
            if (profile == V.ActiveProfileEscape)
            {
                host.AuthorityState.activeUseLedger.ClearEscape();
                GameManager gmEscape = GameManager.HasInstance ? GameManager.Instance : null;
                RoomHandler fromRoom = gmEscape != null && gmEscape.Dungeon != null && gmEscape.Dungeon.data != null
                    ? gmEscape.Dungeon.data.GetAbsoluteRoomFromPosition(origin.ToIntVector2()) : null;
                if (fromRoom == null)
                {
                    host.AuthorityState.activeItemUseRejected++;
                    RejectActiveItemUse(host, connection, itemId, ordinal, profile, requestFlags, point, V.ActiveItemReasonProfile,
                        "the initiator is not in a resolvable room");
                    return;
                }
                host.AuthorityState.activeUseLedger.BeginEscape(fromRoom);
                host.AuthorityState.activeUseLedger.ResolveEscape(host.AuthorityPickTeleporterDestination((TeleporterPrototypeItem)item, fromRoom, requestFlags));
            }
            // Profile 8 needs its creation site resolved before the use is accepted, too: the item's own
            // "enemies in the room" precondition is part of the item's own rule, and an accepted use
            // that then creates nothing would be an item consumed for no entity.  The room and the
            // prefab come from the authority's own dungeon and its own copy of the item.
            if (profile == V.ActiveProfileSummon)
            {
                host.AuthorityState.activeUseLedger.ClearSummon();
                SpawnObjectPlayerItem summon = item as SpawnObjectPlayerItem;
                GameObject prefab = host.AuthoritySummonEntityPrefab(summon);
                GameManager gmSummon = GameManager.HasInstance ? GameManager.Instance : null;
                RoomHandler room = gmSummon != null && gmSummon.Dungeon != null && gmSummon.Dungeon.data != null
                    ? gmSummon.Dungeon.data.GetAbsoluteRoomFromPosition(origin.ToIntVector2()) : null;
                if (prefab == null || room == null)
                {
                    host.AuthorityState.activeItemSummonRefused++;
                    host.AuthorityState.activeItemUseRejected++;
                    RejectActiveItemUse(host, connection, itemId, ordinal, profile, requestFlags, point, V.ActiveItemReasonProfile,
                        prefab == null ? "the item's own spawn prefab is not an entity in this build"
                            : "the initiator is not in a resolvable room");
                    return;
                }
                if (summon != null && summon.RequireEnemiesInRoom
                    && room.GetActiveEnemiesCount(RoomHandler.ActiveEnemyType.All) == 0)
                {
                    host.AuthorityState.activeItemSummonRefused++;
                    host.AuthorityState.activeItemUseRejected++;
                    RejectActiveItemUse(host, connection, itemId, ordinal, profile, requestFlags, point, V.ActiveItemReasonProfile,
                        "the initiator's room has no enemies and the item requires one");
                    return;
                }
                host.AuthorityState.activeUseLedger.PrepareSummon(prefab, room);
            }
            // Profile 9 resolves its cell before the use is accepted, because "the item's own placement
            // rule finds an available cell next to that body" is part of the item's own `CanBeUsed`:
            // accepting a use whose object cannot be created would spend the item for nothing.
            if (profile == V.ActiveProfileRoomObject)
            {
                host.AuthorityState.activeUseLedger.ClearRoomObject();
                GameManager gmRoom = GameManager.HasInstance ? GameManager.Instance : null;
                RoomHandler room = gmRoom != null && gmRoom.Dungeon != null && gmRoom.Dungeon.data != null
                    ? gmRoom.Dungeon.data.GetAbsoluteRoomFromPosition(origin.ToIntVector2()) : null;
                IntVector2? cell = room != null
                    ? room.GetNearestAvailableCell(point, IntVector2.One, CellTypes.FLOOR) : null;
                if (room == null || !cell.HasValue)
                {
                    host.AuthorityState.activeUseLedger.RecordRoomObjectRefusal();
                    host.AuthorityState.activeItemUseRejected++;
                    RejectActiveItemUse(host, connection, itemId, ordinal, profile, requestFlags, point, V.ActiveItemReasonProfile,
                        room == null ? "the initiator is not in a resolvable room"
                            : "the item's own placement rule finds no available cell at the reported point");
                    return;
                }
                host.AuthorityState.activeUseLedger.ReserveRoomObject(cell.Value.ToVector2());
            }
            // Profile 10 resolves the item's own destination before the use is accepted, for the same
            // reason profile 7 does: the destination *is* the item's meaning, and the item's own room
            // preconditions are part of its own `CanBeUsed`/`DoEffect`.
            if (profile == V.ActiveProfileEscapeRope)
            {
                host.AuthorityState.activeUseLedger.ResetRope();
                GameManager gmRope = GameManager.HasInstance ? GameManager.Instance : null;
                RoomHandler fromRoom = gmRope != null && gmRope.Dungeon != null && gmRope.Dungeon.data != null
                    ? gmRope.Dungeon.data.GetAbsoluteRoomFromPosition(origin.ToIntVector2()) : null;
                string refusal = host.AuthorityRopeRefusalReason(fromRoom);
                RoomHandler toRoom = refusal == null ? host.AuthorityResolveRopeDestination(gmRope, fromRoom) : null;
                if (fromRoom == null || toRoom == null)
                {
                    host.AuthorityState.activeItemRopeRefused++;
                    host.AuthorityState.activeItemUseRejected++;
                    RejectActiveItemUse(host, connection, itemId, ordinal, profile, requestFlags, point, V.ActiveItemReasonProfile,
                        refusal != null ? refusal
                            : fromRoom == null ? "the initiator is not in a resolvable room"
                                : "the item's own rule resolves no destination on this floor");
                    return;
                }
                host.AuthorityState.activeUseLedger.PrepareRope(fromRoom, toRoom);
            }
            long rateKey = ActiveItemRateKey(connection.assignedSlot, itemId, profile);
            float allowed;
            if (host.AuthorityState.activeItemNextAllowed.TryGetValue(rateKey, out allowed)
                && Time.unscaledTime < allowed)
            {
                host.AuthorityState.activeItemUseRejected++;
                RejectActiveItemUse(host, connection, itemId, ordinal, profile, requestFlags, point, V.ActiveItemReasonBusy,
                    "inside the acceptance interval", detail);
                return;
            }
            Func<byte> roomEffect = null;
            if (profile == V.ActiveProfileRadialControl || profile == PendingActiveItemRequest.RoomTarget)
            {
                roomEffect = ActiveItemAnswer.prepareRoomEffect(host, connection.assignedSlot, item, origin);
                if (roomEffect == null)
                {
                    host.AuthorityState.activeItemUseRejected++;
                    RejectActiveItemUse(host, connection, itemId, ordinal, profile, requestFlags, point,
                        V.ActiveItemReasonProfile, "no eligible target or current room");
                    return;
                }
            }
            host.AuthorityMarkActiveItemRetired(connection.assignedSlot, ordinal);
            // Reserve before callbacks. Revival and corpse blast can still prove
            // they did nothing if an earlier use took the last target.
            host.AuthorityState.activeItemNextAllowed[rateKey] = Time.unscaledTime + V.ActiveItemMinInterval;
            bool needsTarget = profile == V.ActiveProfileRevive || profile == V.ActiveProfileCorpseBlast;
            if (!needsTarget) host.AuthorityState.activeItemUseAccepted++;
            // R9.13: the item's own effect is this activation's window.  Everything the game's own
            // damage path credits while this call runs belongs to the initiator's activation; the
            // over-time halves of a family (goop ticks, a summoned entity's shots) run outside it and
            // are not carried, which is stated rather than assumed.
            // The outcome is the answer only if the effect itself completed: a family that threw has
            // performed a part of its work that this process cannot enumerate, so the activation is
            // recorded as unknown and nothing is announced as executed.  It is not turned into a
            // rejection either - the item really was spent and the damage it already dealt stays in
            // the ledger - so no answer claims either outcome.  The client's own bounded retry ends
            // without applying anything, and a retransmission is not executed a second time.
            Vector2 applied;
            bool appliedOk;
            try
            {
                applied = host.AuthorityExecuteAuthoritativeActiveProfile(connection.assignedSlot, itemId, item, profile,
                    effectPoint, origin, ordinal, requestFlags, roomEffect, ref detail, out appliedOk);
            }
            catch (Exception error)
            {
                if (needsTarget) host.AuthorityState.activeItemUseAccepted++;
                ReportActiveItemUnknown(host, connection, itemId, ordinal, profile, requestFlags, point,
                    "error=" + error.Message, detail);
                return;
            }
            if (needsTarget)
            {
                // Only a definite no-op is refundable. A partial failure took the unknown path above.
                if (!appliedOk)
                {
                    host.AuthorityState.activeItemNextAllowed.Remove(rateKey);
                    host.AuthorityState.activeItemUseRejected++;
                    RejectActiveItemUse(host, connection, itemId, ordinal, profile, requestFlags, point,
                        V.ActiveItemReasonProfile, profile == V.ActiveProfileCorpseBlast
                            ? "no eligible corpse in room" : "no eligible rescuer or revival target");
                    return;
                }
                host.AuthorityState.activeItemUseAccepted++;
            }
            else if (!appliedOk)
            {
                // The profile's own preflight refused (no destination room, no cell, no prefab, no
                // direction) so nothing ran here: the request point must not be announced as the point
                // an effect used.  The activation is spent natively on the initiator's own copy, so the
                // outcome is indeterminate rather than a rejection - nothing is refunded and nothing is
                // claimed.
                ReportActiveItemUnknown(host, connection, itemId, ordinal, profile, requestFlags, point,
                    "the effect was not applied at any point", detail);
                return;
            }
            host.AuthorityState.activeItemUseExecuted++;
            host.AuthorityState.activeUseLedger.RecordUse("profile=" + profile + " item=" + itemId + " ordinal=" + ordinal + " slot="
                + connection.assignedSlot + " point=" + point + " applied=" + applied);
            host.AuthorityLogBoth("Active-item use executed: " + host.AuthorityState.activeItemUseLast);
            AnswerActiveItemUse(host, connection.assignedSlot, connection.incarnationId, itemId, ordinal, profile,
                requestFlags, point, detail, applied, V.ActiveItemResultExecuted, V.ActiveItemReasonNone);
            if (profile == V.ActiveProfileEscape)
            {
                byte destination = (byte)(host.AuthorityPendingTeleporterResult & V.TeleporterDestinationMask);
                if (destination == V.TeleporterNextFloor || destination == V.TeleporterSewer || destination == V.TeleporterCathedral)
                {
                    GameManager manager = GameManager.Instance;
                    Pixelator.Instance.FadeToBlack(0.5f);
                    if (destination == V.TeleporterNextFloor) manager.DelayedLoadNextLevel(0.5f);
                    else
                    {
                        GameManager.DoMidgameSave(GlobalDungeonData.ValidTilesets.CATHEDRALGEON);
                        manager.DelayedLoadCustomLevel(0.5f, destination == V.TeleporterSewer ? "tt_sewer" : "tt_cathedral");
                    }
                }
            }
        }

        // One place decides what a spent activation with no provable outcome looks like: counted, recorded
        // as a terminal unknown (so its retransmission is answered indeterminate instead of being run a
        // second time), logged, and delivered through the tracked send so a refused datagram is recovered
        // by the slow re-send.  Neither a success nor a rejection is invented for it.
        internal static void ReportActiveItemUnknown(EtgMultiplayerPlugin host, Peer connection, int itemId, uint ordinal, byte profile,
            byte requestFlags, Vector2 point, string detail, byte profileDetail)
        {
            host.AuthorityState.activeItemUseUnknown++;
            host.AuthorityState.activeItemUseIndeterminate++;
            host.AuthorityState.activeItemResendTrace.RecordUnknown(profile, itemId, ordinal, connection.assignedSlot, detail);
            if (profile == V.ActiveProfileGoopLine)
                RememberActiveItemAnswer(host, connection.assignedSlot, connection.incarnationId, itemId, ordinal,
                    profile, requestFlags, point, point, V.ActiveItemResultExecuted, V.ActiveItemReasonNone, true, profileDetail);
            else
                RememberActiveItemAnswer(host, connection.assignedSlot, connection.incarnationId, itemId, ordinal,
                    profile, requestFlags, point, point, V.ActiveItemResultExecuted, V.ActiveItemReasonNone, true);
            host.AuthorityLogBoth("Active-item execution outcome is indeterminate (the damage it already dealt is still"
                + " credited and no answer claims it ran): " + host.AuthorityState.activeItemUseLastUnknown);
            // The terminal unknown goes out through the same tracked delivery as every other outcome,
            // so a refused send or a lost datagram is recovered by the slow re-send and the record is
            // released as soon as its initiator confirms it received the unknown.
            Dictionary<uint, ActiveItemAnswer> unknownTable =
                ActiveItemAnswerTable(host, connection.assignedSlot, connection.incarnationId);
            ActiveItemAnswer unknownEntry;
            if (unknownTable.TryGetValue(ordinal, out unknownEntry))
                SendActiveItemAnswerToConsumers(host, unknownEntry, ordinal);
            else
                AnswerActiveItemIndeterminate(host, connection, itemId, ordinal, profile, point);
        }

        // The item's own reach for the profile in question, read from the same fields the native code
        // uses (never from the wire).
        internal static float ActiveItemReach(EtgMultiplayerPlugin host, PlayerItem item, byte profile)
        {
            if (profile == V.ActiveProfileStrike || profile == V.ActiveProfileGoopCircle)
            {
                TargetedAttackPlayerItem targeted = item as TargetedAttackPlayerItem;
                return targeted != null ? targeted.maxDistance + 1f : 0f;
            }
            // The native line starts exactly startDistance in front of the user, so that is the whole
            // reach of the point the request carries; the line's own length stays the item's business.
            DirectionalAttackActiveItem directional = item as DirectionalAttackActiveItem;
            if (directional != null) return directional.startDistance + 1f;
            // The shield and heal profiles are slot-scoped (see ActiveItemNoReachCheck): their centre is
            // the initiator's own body, so the reported point carries no meaning to check; everything
            // else here is a body-centred report and only the slack of the replicated pose is allowed.
            if (profile == V.ActiveProfileShield || profile == V.ActiveProfileHeal
                || profile == V.ActiveProfileEscape || profile == V.ActiveProfileSummon
                || profile == V.ActiveProfileCorpseBlast || profile == V.ActiveProfileRevive
                || profile == V.ActiveProfileDrill || profile == V.ActiveProfileCheeseWheel)
                return V.ActiveItemNoReachCheck;
            return 2f;
        }

        internal static void RejectActiveItemUse(EtgMultiplayerPlugin host, Peer connection, int itemId, uint ordinal, byte profile, byte flags,
            Vector2 requestPoint, byte reason, string detail, byte profileDetail = 0)
        {
            host.AuthorityState.activeItemResendTrace.RecordReject(profile, itemId, ordinal, reason, detail);
            host.AuthorityLogBoth("Active-item use rejected: " + host.AuthorityState.activeItemUseLastReject);
            AnswerActiveItemUse(host, connection.assignedSlot, connection.incarnationId, itemId, ordinal, profile,
                flags, requestPoint, profileDetail, requestPoint, V.ActiveItemResultRejected, reason);
        }
    }
}
