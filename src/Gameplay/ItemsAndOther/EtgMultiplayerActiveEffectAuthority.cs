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

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        internal sealed class ActiveItemAnswer
        {
            // Installed with the native item hooks. Preflight returns null on refusal and never
            // touches the world; only the admitted, once-per-ordinal call invokes the returned action.
            public static Func<EtgMultiplayerPlugin, int, PlayerItem, Vector2, Func<byte>> prepareRoomEffect;
            // The exact bytes that went on the wire (null for a recorded unknown outcome, which is
            // answered with the terminal `Indeterminate` rejection instead).
            public byte[] packet;
            public byte result;
            public byte reason;
            public int itemId;
            public byte profile;
            public bool unknown;
            // The result contract's own state: what the *request* said (so a duplicate that contradicts
            // it is recognised instead of being answered with the old result), which world generation the
            // record describes, whether the initiator confirmed it (only confirmed records may be
            // reclaimed), and when the authority may slow-resend it while it is under pressure.
            public byte flags;
            public Vector2 requestPoint;
            public Vector2 appliedPoint;
            public int generation;
            public bool confirmed;
            // Every authenticated slot that has to be able to see this result (captured when the
            // activation was admitted), which of them already confirmed it, and whether the initiator
            // itself confirmed - a result is settled only when all of them have, so a consumer whose
            // first delivery was refused (`WouldBlock`) keeps the record alive for the slow re-send.
            public readonly HashSet<int> consumers = new HashSet<int>();
            public readonly HashSet<int> acked = new HashSet<int>();
            // Who each consumer was when the result was admitted: a slot that changes hands is a different
            // process, and only that provable rebind - never a temporary gap in the peer map - retires a
            // consumer that has not confirmed yet.
            public readonly Dictionary<int, Guid> consumerIncarnations = new Dictionary<int, Guid>();
            public int ownerSlot;
            public bool ownerAcked;
            public bool escapeWorldPending;
            public bool unknownAcked;
            public float nextResendAt;
            public int resumeAtPeer;

            public struct Delivery
            {
                public int attempts, sent;
                public bool complete; // False when the next consumer must wait for another frame.
            }

            // One bounded ledger for the whole host. Key by answer object, not ordinal:
            // different owners and world generations can both have an ordinal 1.
            public sealed class ResendBudget
            {
                private readonly ActiveItemAnswer[] answers = new ActiveItemAnswer[ActiveItemResendQuota];
                private readonly int[] slots = new int[ActiveItemResendQuota];
                private int used;
                private int? updateFrame;
                private float standaloneTime = float.NaN;

                private void Reset()
                {
                    if (used != 0) Array.Clear(answers, 0, used);
                    used = 0;
                }

                public void BeginFrame()
                {
                    if (updateFrame == Time.frameCount) return;
                    updateFrame = Time.frameCount;
                    Reset();
                }

                public bool HasRoom
                {
                    get
                    {
                        // Standalone simulations have no Update. Once the frame driver
                        // is active only BeginFrame can refill, even across world resets.
                        if (!updateFrame.HasValue && standaloneTime != Time.unscaledTime)
                        {
                            standaloneTime = Time.unscaledTime;
                            Reset();
                        }
                        return used < ActiveItemResendQuota;
                    }
                }

                public enum Charge { Spent, Duplicate, Full }

                public Charge Spend(ActiveItemAnswer answer, int slot, bool ownerOnly)
                {
                    bool room = HasRoom;
                    for (int i = 0; i < used; i++)
                        if (ReferenceEquals(answers[i], answer) && slots[i] == slot) return Charge.Duplicate;
                    // Receive runs before the sweep. Leave it a turn even under continuous retries.
                    if (!room || (ownerOnly && used == ActiveItemResendQuota - 1)) return Charge.Full;
                    answers[used] = answer;
                    slots[used++] = slot;
                    return Charge.Spent;
                }
            }
        }

        private static long ActiveItemRateKey(int slot, int itemId, byte profile)
        {
            return ((long)slot << 40) | ((long)(uint)itemId << 8) | profile;
        }

        private void ClearActiveItemSlotReceipts(int slot)
        {
            activeEffectsState.activeItemAckPackets.Remove(slot);
            activeEffectsState.activeItemAckOrder.Remove(slot);
            for (int index = activeEffectsState.activeItemHealAppliedKeys.Count - 1; index >= 0; index--)
                if ((int)(activeEffectsState.activeItemHealAppliedKeys[index] >> 32) == slot) activeEffectsState.activeItemHealAppliedKeys.RemoveAt(index);
            for (int index = activeEffectsState.activeItemEscapeAppliedKeys.Count - 1; index >= 0; index--)
                if ((int)(activeEffectsState.activeItemEscapeAppliedKeys[index] >> 32) == slot) activeEffectsState.activeItemEscapeAppliedKeys.RemoveAt(index);
            for (int index = activeEffectsState.activeItemRopeAppliedKeys.Count - 1; index >= 0; index--)
                if ((int)(activeEffectsState.activeItemRopeAppliedKeys[index] >> 32) == slot) activeEffectsState.activeItemRopeAppliedKeys.RemoveAt(index);
            for (int index = teleporterFlashApplied.Count - 1; index >= 0; index--)
                if ((int)(teleporterFlashApplied[index] >> 32) == slot) teleporterFlashApplied.RemoveAt(index);
        }

        private bool IsAnyManagedActiveItem(PlayerItem item)
        {
            if (item == null) return false;
            return IsManagedActiveProfile(item, ActiveProfileRevive)
                || IsManagedActiveProfile(item, ActiveProfileDrill)
                || IsManagedActiveProfile(item, ActiveProfileStrike)
                || IsManagedActiveProfile(item, ActiveProfileGoopCircle)
                || IsManagedActiveProfile(item, ActiveProfileGoopLine)
                || IsManagedActiveProfile(item, ActiveProfileRadialControl)
                || IsManagedActiveProfile(item, PendingActiveItemRequest.RoomTarget)
                || IsManagedActiveProfile(item, ActiveProfileShield)
                || IsManagedActiveProfile(item, ActiveProfileHeal)
                || IsManagedActiveProfile(item, ActiveProfileEscape)
                || IsManagedActiveProfile(item, ActiveProfileSummon)
                || IsManagedActiveProfile(item, ActiveProfileRoomObject)
                || IsManagedActiveProfile(item, ActiveProfileCorpseBlast)
                || IsManagedActiveProfile(item, ActiveProfileEscapeRope)
                || IsManagedActiveProfile(item, ActiveProfileCheeseWheel);
        }

        private void ClearActiveItemNextAllowedForSlot(int slot)
        {
            if (activeEffectsState.activeItemNextAllowed.Count == 0) return;
            activeEffectsState.activeItemRateKeyScratch.Clear();
            foreach (KeyValuePair<long, float> entry in activeEffectsState.activeItemNextAllowed)
            {
                if ((int)(entry.Key >> 40) == slot)
                    activeEffectsState.activeItemRateKeyScratch.Add(entry.Key);
            }
            for (int i = 0; i < activeEffectsState.activeItemRateKeyScratch.Count; i++)
                activeEffectsState.activeItemNextAllowed.Remove(activeEffectsState.activeItemRateKeyScratch[i]);
            activeEffectsState.activeItemRateKeyScratch.Clear();
        }

        private void RetireActiveItemAnswersForRebind(int slot, Guid incarnation)
        {
            Guid bound;
            if (incarnation == Guid.Empty || (activeEffectsState.activeItemAnswerIncarnation.TryGetValue(slot, out bound) && bound != incarnation))
            {
                if (activeEffectsState.activeItemAnswerIncarnation.TryGetValue(slot, out bound))
                {
                    activeEffectsState.activeItemAnswerIncarnation.Remove(slot);
                    activeEffectsState.activeItemAnswers.Remove(bound);
                    activeEffectsState.activeItemAnswerOrder.Remove(bound);
                }
                activeEffectsState.activeItemWatermarks.Remove(slot);
                activeEffectsState.activeItemRetiredBits.Remove(slot);
                activeEffectsState.activeItemShieldUntil.Remove(slot);
                RetireCheeseWheelSlot(slot);
                ClearActiveItemSlotReceipts(slot);
                ClearActiveItemNextAllowedForSlot(slot);
                activeEffectsState.activeItemAnswerSlotRebinds++;
                LogBoth("Active-item answer cache rebound: slot " + slot
                    + " changed connection, the previous incarnation's answers and watermark are dropped");
            }
        }

        // The answer table of one connection incarnation, rebound whenever a slot changes hands.
        private Dictionary<uint, ActiveItemAnswer> ActiveItemAnswerTable(int slot, Guid incarnation)
        {
            RetireActiveItemAnswersForRebind(slot, incarnation);
            activeEffectsState.activeItemAnswerIncarnation[slot] = incarnation;
            Dictionary<uint, ActiveItemAnswer> table;
            if (!activeEffectsState.activeItemAnswers.TryGetValue(incarnation, out table))
            {
                table = new Dictionary<uint, ActiveItemAnswer>();
                activeEffectsState.activeItemAnswers[incarnation] = table;
            }
            return table;
        }

        // The admission decision happens *before* anything is resolved or executed: a full record refuses
        // the new activation (with a `Deferred` answer, so nothing is claimed and nothing is lost) instead
        // of executing an effect whose result it could not then stand behind.  Only records the initiator
        // confirmed may be reclaimed - an unconfirmed result never disappears to make room.
        private bool EnsureActiveItemAnswerRoom(Guid incarnation, Dictionary<uint, ActiveItemAnswer> table)
        {
            if (table.Count < ActiveItemAnswerCapacityPerSlot) return true;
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
            PruneActiveItemAnswerOrder(incarnation, table);
            activeEffectsState.activeItemAnswerEvicted++;
            LogBoth("Active-item answer record reclaimed: ordinal " + victim
                + " was confirmed by its initiator");
            return true;
        }

        // A confirmed victim need not be at the head: keep unresolved older ordinals in order.
        private void PruneActiveItemAnswerOrder(Guid incarnation, Dictionary<uint, ActiveItemAnswer> table)
        {
            Queue<uint> order;
            if (!activeEffectsState.activeItemAnswerOrder.TryGetValue(incarnation, out order)) return;
            for (int left = order.Count; left > 0; left--)
            {
                uint ordinal = order.Dequeue();
                if (table.ContainsKey(ordinal)) order.Enqueue(ordinal);
            }
        }

        // One fair sweep for the entire host, never one quota per owner or per incoming request.
        // Keep stable positions even when some answers are not due. A partial fan-out resumes
        // before the next answer, so the last recipient cannot starve at low frame rates.
        private void ResendUnconfirmedActiveItemAnswers(float now)
        {
            activeEffectsState.activeItemResendScratch.Clear();
            foreach (Dictionary<uint, ActiveItemAnswer> table in activeEffectsState.activeItemAnswers.Values)
                foreach (KeyValuePair<uint, ActiveItemAnswer> pair in table)
                    activeEffectsState.activeItemResendScratch.Add(pair);
            for (int left = activeEffectsState.activeItemResendScratch.Count; left > 0 && activeEffectsState.activeItemResendsLeft.HasRoom; left--)
            {
                if (activeEffectsState.activeItemResendCursor >= activeEffectsState.activeItemResendScratch.Count) activeEffectsState.activeItemResendCursor = 0;
                KeyValuePair<uint, ActiveItemAnswer> pair = activeEffectsState.activeItemResendScratch[activeEffectsState.activeItemResendCursor];
                ActiveItemAnswer entry = pair.Value;
                if (!entry.confirmed && entry.packet != null && now >= entry.nextResendAt)
                {
                    ActiveItemAnswer.Delivery delivery = SendActiveItemAnswerToConsumers(entry, pair.Key, true);
                    if (delivery.sent != 0)
                    {
                        activeEffectsState.activeItemAnswerResends += delivery.sent;
                        if (verboseLogs) LogBoth("Active-item unconfirmed answer re-sent: ordinal " + pair.Key);
                    }
                    if (!delivery.complete) break;
                    entry.nextResendAt = now + ActiveItemAnswerResendInterval;
                }
                activeEffectsState.activeItemResendCursor++;
            }
            activeEffectsState.activeItemResendScratch.Clear();
        }

        private bool TryPeerBySlot(int slot, out Peer peer)
        {
            peer = null;
            if (slot <= 0) return false;
            foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
            {
                if (pair.Value != null && pair.Value.assignedSlot == slot) { peer = pair.Value; return true; }
            }
            return false;
        }

        // One recorded outcome is delivered to every consumer that has not confirmed it yet.  A per-peer
        // send is what makes a refused delivery recoverable: the refusal is counted, the record stays
        // alive, and the slow re-send comes back to exactly the consumers that are still missing it.
        private ActiveItemAnswer.Delivery SendActiveItemAnswerToConsumers(ActiveItemAnswer entry, uint ordinal,
            bool retry = false, bool ownerOnly = false)
        {
            ActiveItemAnswer.Delivery delivery = new ActiveItemAnswer.Delivery();
            int resume = retry && !ownerOnly ? entry.resumeAtPeer : 0;
            int index = 0;
            foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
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
                    activeEffectsState.activeItemAnswerStaleIdentity++;
                    if (!retry) LogBoth("Active-item answer for ordinal " + ordinal + " is not delivered to slot "
                        + peer.assignedSlot + ": a different process holds that seat now");
                    continue;
                }
                // A direct duplicate is answered only to its owner. Other consumers recover on tick.
                if ((entry.unknown || ownerOnly) && peer.assignedSlot != entry.ownerSlot) continue;
                if (retry)
                {
                    // Charge before transport, including WouldBlock. A direct replay must
                    // not suppress other consumers when the scheduled sweep reaches it.
                    ActiveItemAnswer.ResendBudget.Charge charge = activeEffectsState.activeItemResendsLeft.Spend(entry, peer.assignedSlot, ownerOnly);
                    if (charge == ActiveItemAnswer.ResendBudget.Charge.Duplicate) continue;
                    if (charge == ActiveItemAnswer.ResendBudget.Charge.Full)
                    {
                        if (!ownerOnly) entry.resumeAtPeer = index - 1;
                        return delivery;
                    }
                }
                delivery.attempts++;
                SendResult sent = TrySendWorldPacketToPeer(entry.packet, pair.Key);
                if (sent == SendResult.Sent || sent == SendResult.BufferConsumed)
                {
                    delivery.sent++;
                    continue;
                }
                activeEffectsState.activeItemAnswerWouldBlock++;
                if (!retry || verboseLogs) LogBoth("Active-item answer for ordinal " + ordinal + " was refused by the transport for slot "
                    + peer.assignedSlot + " (" + sent + "); the record is kept and re-sent");
            }
            if (!ownerOnly) entry.resumeAtPeer = 0;
            delivery.complete = true;
            if (ownerOnly && delivery.sent != 0)
            {
                if (entry.unknown)
                {
                    activeEffectsState.activeItemUseUnprovenReplay++;
                    activeEffectsState.activeItemUseIndeterminate++;
                    activeEffectsState.activeItemUseLastReplay = "indeterminate ordinal=" + ordinal + " slot=" + entry.ownerSlot;
                    LogBoth("Active-item retransmission of ordinal " + ordinal + " on slot "
                        + entry.ownerSlot + " is answered as indeterminate");
                }
                else
                {
                    activeEffectsState.activeItemUseDuplicates++;
                    activeEffectsState.activeItemUseReplays++;
                    activeEffectsState.activeItemUseLastReplay = "ordinal=" + ordinal + " slot=" + entry.ownerSlot
                        + " result=" + entry.result + " reason=" + entry.reason
                        + " item=" + entry.itemId + " profile=" + entry.profile;
                    LogBoth("Active-item retransmission replayed from the recorded answer: "
                        + activeEffectsState.activeItemUseLastReplay);
                }
            }
            return delivery;
        }

        // A profile whose meaning includes a local half on processes other than the initiator.  The
        // strike's presentation is the reason this is not just the heal: `HandleActiveItemUsed` builds the
        // explosion effect on *every* receiver, so a filtered delivery that only reached the initiator
        // would drop a player-visible effect that used to arrive by broadcast.
        private static bool ActiveProfileHasSharedHalf(byte profile)
        {
            return profile == ActiveProfileHeal || profile == ActiveProfileStrike;
        }

        // Read-only view of the real session roster (`participants`, keyed by participant identity): an
        // explicit `ReleaseDepartedSeat` removes the entry, while a peer that merely times out keeps its
        // seat until the session ends.  This is what tells "temporarily disconnected" apart from
        // "departed", instead of treating every missing peer as gone.
        private bool ParticipantStillHoldsSlot(int slot)
        {
            foreach (KeyValuePair<Guid, Peer> pair in participants)
            {
                Peer seat = pair.Value;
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
        private bool IsActiveItemAnswerSettled(ActiveItemAnswer entry)
        {
            if (entry.unknown) return entry.unknownAcked;
            if (!entry.ownerAcked) return false;
            foreach (int slot in entry.consumers)
            {
                if (entry.acked.Contains(slot)) continue;
                Peer peer;
                Guid bound;
                bool boundIdentity = entry.consumerIncarnations.TryGetValue(slot, out bound);
                if (TryPeerBySlot(slot, out peer))
                {
                    // A slot that provably runs a different process now does not inherit the old effect.
                    if (boundIdentity && peer.incarnationId != bound) continue;
                    return false;
                }
                // No live connection for that seat: still a participant (a timed-out peer keeps its seat)
                // means the result has to stay open for it; only a released seat retires the consumer.
                if (ParticipantStillHoldsSlot(slot)) return false;
            }
            return true;
        }

        // Record the outcome of one activation.  The first recorded outcome of an ordinal is the truth
        // and is never replaced: a later packet that reuses the ordinal cannot rewrite what was
        // answered.  `unknown` records an outcome the authority cannot stand behind (its effect threw
        // after possibly doing part of its work): it is remembered so a retransmission is not executed
        // a second time, and it is answered with the terminal `Indeterminate` rejection, never with a
        // claim the authority cannot support.
        private void RememberActiveItemAnswer(int slot, Guid incarnation, int itemId, uint ordinal,
            byte profile, byte flags, Vector2 requestPoint, Vector2 answerPoint, byte result, byte reason,
            bool unknown, byte detail = 0)
        {
            Dictionary<uint, ActiveItemAnswer> table = ActiveItemAnswerTable(slot, incarnation);
            if (table.ContainsKey(ordinal) || table.Count >= ActiveItemAnswerCapacityPerSlot) return;
            ActiveItemAnswer answer = new ActiveItemAnswer();
            answer.nextResendAt = Time.unscaledTime + ActiveItemAnswerResendInterval;
            answer.unknown = unknown;
            answer.result = result;
            answer.reason = reason;
            answer.itemId = itemId;
            answer.profile = profile;
            answer.flags = flags;
            answer.requestPoint = requestPoint;
            answer.appliedPoint = answerPoint;
            answer.ownerSlot = slot;
            answer.generation = activeEffectsState.activeItemAnswerGeneration;
            // An unknown outcome is recorded with the terminal `Indeterminate` bytes, so a retransmission
            // replays exactly what was sent the first time instead of a claim the authority cannot back.
            answer.packet = BuildActiveItemUsedPacket(slot, itemId, ordinal, profile, answerPoint,
                unknown ? ActiveItemResultRejected : result,
                unknown ? ActiveItemReasonIndeterminate : reason);
            if (answer.packet == null) return;
            if (profile == ActiveProfileGoopLine || profile == ActiveProfileRadialControl)
                answer.packet[27] = detail;
            // Late receipts are reconstructed from the result. Even terminal unknowns
            // need the original flags (including corpse synergies) to match the record.
            answer.packet[ActiveItemRequestFlagsOffset] = flags;
            if (!unknown && result == ActiveItemResultExecuted)
            {
                if (profile == ActiveProfileEscape)
                {
                    answer.packet[27] = pendingTeleporterResult;
                    answer.escapeWorldPending = (pendingTeleporterResult & TeleporterDestinationMask) == TeleporterRoom;
                }
            }
            // Every authenticated process that has to apply the shared half of this result.  A profile
            // that reaches other processes has a local half on *every* process: the heal applies to each
            // body (6), and the strike's explosion presentation is built locally by every receiver (1).
            // For the profiles whose effect is replicated as world state instead (8/9) or that only move
            // their own initiator (7/10) the initiator's receipt is the whole contract, and a consumer
            // that will never apply anything must not keep a record alive.
            foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
            {
                Peer peer = pair.Value;
                if (peer == null || peer.assignedSlot <= 0) continue;
                if (peer.assignedSlot != slot
                    && (unknown || result != ActiveItemResultExecuted || !ActiveProfileHasSharedHalf(profile))) continue;
                answer.consumers.Add(peer.assignedSlot);
                answer.consumerIncarnations[peer.assignedSlot] = peer.incarnationId;
            }
            // The initiator is always a consumer, even if the peer map has no live entry for it right now.
            answer.consumers.Add(slot);
            if (slot == 0 && profile == ActiveProfileHeal)
            {
                answer.ownerAcked = true;
                answer.acked.Add(slot);
            }
            table[ordinal] = answer;
            // A definite rejection is terminal even after its confirmed answer is reclaimed.
            // Keep the rejection retired without treating unseen lower ordinals as executed.
            if (!unknown && result == ActiveItemResultRejected
                && reason >= ActiveItemReasonUnknownItem && reason <= ActiveItemReasonProfile)
                MarkActiveItemRetired(slot, ordinal);
            Queue<uint> order;
            if (!activeEffectsState.activeItemAnswerOrder.TryGetValue(incarnation, out order))
            {
                order = new Queue<uint>(ActiveItemAnswerCapacityPerSlot);
                activeEffectsState.activeItemAnswerOrder[incarnation] = order;
            }
            order.Enqueue(ordinal);
        }

        // Answer an activation: record the exact bytes first, then hand them to the tracked consumers.
        private void AnswerActiveItemUse(int slot, Guid incarnation, int itemId, uint ordinal, byte profile,
            byte flags, Vector2 requestPoint, Vector2 applied, byte result, byte reason)
        {
            AnswerActiveItemUse(slot, incarnation, itemId, ordinal, profile, flags, requestPoint, 0,
                applied, result, reason);
        }

        private void AnswerActiveItemUse(int slot, Guid incarnation, int itemId, uint ordinal, byte profile,
            byte flags, Vector2 requestPoint, byte detail, Vector2 applied, byte result, byte reason)
        {
            RememberActiveItemAnswer(slot, incarnation, itemId, ordinal, profile, flags, requestPoint,
                applied, result, reason, false, detail);
            Dictionary<uint, ActiveItemAnswer> table = ActiveItemAnswerTable(slot, incarnation);
            ActiveItemAnswer entry;
            if (table.TryGetValue(ordinal, out entry)) SendActiveItemAnswerToConsumers(entry, ordinal);
        }

        // The two answers that carry no outcome at all: `Deferred` (not admitted yet - keep the pending)
        // and `Indeterminate` (the authority cannot stand behind what happened - terminal, no refund, no
        // replay).  Neither is ever recorded as a result, and neither claims the world changed.
        private void AnswerActiveItemDeferred(Peer connection, int itemId, uint ordinal, byte profile,
            Vector2 requestPoint)
        {
            SendActiveItemUsed(connection, itemId, ordinal, profile, requestPoint,
                ActiveItemResultRejected, ActiveItemReasonDeferred);
        }

        private void AnswerActiveItemIndeterminate(Peer connection, int itemId, uint ordinal, byte profile,
            Vector2 requestPoint)
        {
            SendActiveItemUsed(connection, itemId, ordinal, profile, requestPoint,
                ActiveItemResultRejected, ActiveItemReasonIndeterminate);
        }

        private void HandleActiveItemUse(byte[] packet, PeerHandle source)
        {
            if (IsClient || !hosting || !sessionStarted || packet == null
                || packet.Length != ActiveItemUseDatagramSize) return;
            Peer connection;
            if (!peers.TryGetValue(source, out connection) || connection == null
                || connection.assignedSlot <= 0 || connection.assignedSlot > MaxPeers) return;
            // Validate before receipts, lease ends or answer admission can change state.
            if (packet[4] != MsgActiveItemUse || packet[7] != ProtocolRevision
                || packet[5] != connection.assignedSlot || BitConverter.ToUInt32(packet, 12) == 0
                || !IsFinite(BitConverter.ToSingle(packet, 16)) || !IsFinite(BitConverter.ToSingle(packet, 20)))
            {
                activeEffectsState.activeItemUseInvalid++;
                return;
            }
            PlayerItem item = ReadActiveItem(BitConverter.ToInt32(packet, 8));
            if (item == null) { activeEffectsState.activeItemUseInvalid++; return; }
            int itemId = item.PickupObjectId;
            uint ordinal = BitConverter.ToUInt32(packet, 12);
            Vector2 point = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            byte profile = packet[ActiveItemProfileOffset];
            // 发起端对"自己身上有没有这两个协同"的结论（只有 profile 11 读它，见
            // `ActiveItemRequestFlagsOffset`）。
            byte requestFlags = packet[ActiveItemRequestFlagsOffset];
            byte detail = profile == ActiveProfileGoopLine ? packet[27] : (byte)0;
            // The initiator's receipt for one result.  It reuses the accepted ordinal and this opcode, so
            // it only confirms that result - nothing is resolved or executed here.
            if ((requestFlags & ActiveItemRequestFlagsReceipt) != 0)
            {
                HandleActiveItemAnswerConfirmation(connection, packet, itemId, ordinal, point, profile,
                    requestFlags);
                return;
            }
            // A retransmission is answered from the outcome actually recorded for this activation - the
            // authority's applied result, byte for byte - and never runs the effect again.  The
            // watermark is consulted only to recognise an ordinal this authority has no record of: it
            // proves an ordinal was reached, not that it ran, and it carries no point at all, so such a
            // request is answered with nothing rather than with a claim the authority cannot support.
            Dictionary<uint, ActiveItemAnswer> answers = ActiveItemAnswerTable(connection.assignedSlot,
                connection.incarnationId);
            if (HandleActiveItemShieldEndRequest(connection.assignedSlot, source, item, ordinal,
                profile, requestFlags, point)) return;
            if (HandleActiveItemCheeseEndRequest(connection.assignedSlot, source, item, ordinal,
                profile, requestFlags, point)) return;
            ActiveItemAnswer recorded;
            if (answers.TryGetValue(ordinal, out recorded) && recorded.generation != activeEffectsState.activeItemAnswerGeneration)
            {
                // A record of a previous world generation is not a record of this one.
                answers.Remove(ordinal);
                PruneActiveItemAnswerOrder(connection.incarnationId, answers);
                recorded = null;
            }
            if (recorded != null)
            {
                if (!recorded.unknown && (recorded.itemId != itemId || recorded.profile != profile
                    || recorded.flags != requestFlags
                    || (profile == ActiveProfileGoopLine && recorded.packet[27] != detail)
                    || recorded.requestPoint.x != point.x || recorded.requestPoint.y != point.y))
                {
                    // The same ordinal with a different activation is a contradiction, not a
                    // retransmission: answering it with the recorded result would hand the initiator a
                    // result of something it never asked for.  It is deferred instead, so the initiator's
                    // legal pending keeps retrying its own unchanged request and converges on the record.
                    activeEffectsState.activeItemUseConflicts++;
                    activeEffectsState.activeItemUseLastReplay = "conflict ordinal=" + ordinal + " slot="
                        + connection.assignedSlot;
                    LogBoth("Active-item ordinal " + ordinal + " on slot " + connection.assignedSlot
                        + " contradicts the recorded activation; deferred instead of answered");
                    AnswerActiveItemDeferred(connection, itemId, ordinal, profile, point);
                    return;
                }
                SendActiveItemAnswerToConsumers(recorded, ordinal, true, true);
                return;
            }
            uint watermark;
            if (activeEffectsState.activeItemWatermarks.TryGetValue(connection.assignedSlot, out watermark) && ordinal <= watermark
                && (ActiveEffectRetirementRules.IsOutside(watermark - ordinal)
                    || ActiveEffectRetirementRules.IsMarked(activeEffectsState.activeItemRetiredBits[connection.assignedSlot], watermark - ordinal)))
            {
                activeEffectsState.activeItemUseUnprovenReplay++;
                activeEffectsState.activeItemUseLastReplay = "unproven ordinal=" + ordinal + " slot=" + connection.assignedSlot;
                LogBoth("Active-item retransmission of ordinal " + ordinal + " on slot "
                    + connection.assignedSlot + " is retired or outside the retirement window with no recorded outcome;"
                    + " it is neither executed nor answered as executed");
                return;
            }
            // Admission: the answer slot is reserved before any part of the activation is resolved (the
            // escape pick consumes randomness) or executed.  A record full of unconfirmed results defers
            // the activation instead of running an effect whose result could not be stood behind, and the
            // authority slow-resends those unconfirmed answers so their initiators can confirm them.
            if (!EnsureActiveItemAnswerRoom(connection.incarnationId, answers))
            {
                activeEffectsState.activeItemUseDeferred++;
                activeEffectsState.activeItemUseLastReplay = "deferred-full ordinal=" + ordinal + " slot="
                    + connection.assignedSlot;
                LogBoth("Active-item activation deferred: the answer record of slot "
                    + connection.assignedSlot + " is full of unconfirmed results");
                AnswerActiveItemDeferred(connection, itemId, ordinal, profile, point);
                return;
            }
            // The item has to exist in this build and really have the capability this profile is
            // about; the numbers come from this process's own database, never from the wire.
            if (!IsManagedActiveProfile(item, profile))
            {
                activeEffectsState.activeItemUseRejected++;
                RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point, ActiveItemReasonProfile,
                    "item does not provide profile " + profile + " in this build", detail);
                return;
            }
            CheeseWheelLease lease;
            if (profile == ActiveProfileCheeseWheel && activeEffectsState.cheeseWheelLeases.TryGetValue(connection.assignedSlot, out lease)
                && lease.sessionEpoch == sessionEpoch && (ordinal <= lease.endedThrough || ordinal <= lease.ordinal))
            {
                activeEffectsState.activeItemUseRejected++;
                RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point, ActiveItemReasonBusy,
                    "cheese wheel already ended or superseded");
                return;
            }
            // The reported point has to be a place this item could really reach from where its user
            // actually is: the reach is the item's own, and the position is the one the session
            // already replicates for that peer.
            Vector2 origin;
            if (!TryCoopPosition(connection.assignedSlot, out origin))
            {
                activeEffectsState.activeItemUseRejected++;
                RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point, ActiveItemReasonAbsentUser,
                    "the initiator has no replicated position", detail);
                return;
            }
            float reach = ActiveItemReach(item, profile);
            float distance = (point - origin).magnitude;
            // A negative reach means this profile is slot-scoped and the reported point is not part of
            // its meaning: the shield is centred on the owner's own body, so the window is what matters
            // (the host's replicated pose can legitimately lag a teleport by more than the body's width,
            // measured as "profile=5 item=447 ordinal=5 reason=2 [distance=25 reach=2]").
            if (reach >= 0f && distance > reach)
            {
                activeEffectsState.activeItemUseRejected++;
                RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point, ActiveItemReasonRange,
                    "distance=" + distance + " reach=" + reach, detail);
                return;
            }
            Vector2 effectPoint = point;
            if (profile == ActiveProfileGoopLine
                && !PendingActiveItemRequest.ResolveLineAim(requestFlags, detail, point, origin, out effectPoint))
            {
                activeEffectsState.activeItemUseRejected++;
                RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point,
                    ActiveItemReasonRange, "invalid line aim", detail);
                return;
            }
            if (profile == ActiveProfileDrill)
            {
                drillRequest.ClearRequestChest();
                Peer remote;
                RoomHandler room = remotePlayers.TryGetValue(connection.assignedSlot, out remote)
                    ? ResolveRemoteRoom(remote) : null;
                foreach (DrillTransitionContext running in drillHostRooms.Values)
                    if (running.Source == room)
                    {
                        RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point,
                            ActiveItemReasonBusy, "the source room already has its shared drill battle");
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
                            drillRequest.SelectChest(chest);
                        break;
                    }
                if (drillRequest.RequestChest == null)
                {
                    RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point,
                        ActiveItemReasonProfile, "the original drill chest/range/room rule refused the request");
                    return;
                }
            }
            // Profile 7 needs its destination resolved *before* the use is accepted: picking it
            // consumes randomness, so it happens once, and an unresolvable destination is a rejection
            // (never an accepted use that does nothing).
            if (profile == ActiveProfileEscape)
            {
                activeEffectsState.pendingEscapeFrom = null;
                activeEffectsState.pendingEscapeTo = null;
                GameManager gmEscape = GameManager.HasInstance ? GameManager.Instance : null;
                RoomHandler fromRoom = gmEscape != null && gmEscape.Dungeon != null && gmEscape.Dungeon.data != null
                    ? gmEscape.Dungeon.data.GetAbsoluteRoomFromPosition(origin.ToIntVector2()) : null;
                if (fromRoom == null)
                {
                    activeEffectsState.activeItemUseRejected++;
                    RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point, ActiveItemReasonProfile,
                        "the initiator is not in a resolvable room");
                    return;
                }
                activeEffectsState.pendingEscapeFrom = fromRoom;
                activeEffectsState.pendingEscapeTo = PickTeleporterDestination((TeleporterPrototypeItem)item, fromRoom, requestFlags);
            }
            // Profile 8 needs its creation site resolved before the use is accepted, too: the item's own
            // "enemies in the room" precondition is part of the item's own rule, and an accepted use
            // that then creates nothing would be an item consumed for no entity.  The room and the
            // prefab come from the authority's own dungeon and its own copy of the item.
            if (profile == ActiveProfileSummon)
            {
                activeEffectsState.pendingSummonPrefab = null;
                activeEffectsState.pendingSummonRoom = null;
                SpawnObjectPlayerItem summon = item as SpawnObjectPlayerItem;
                GameObject prefab = SummonEntityPrefab(summon);
                GameManager gmSummon = GameManager.HasInstance ? GameManager.Instance : null;
                RoomHandler room = gmSummon != null && gmSummon.Dungeon != null && gmSummon.Dungeon.data != null
                    ? gmSummon.Dungeon.data.GetAbsoluteRoomFromPosition(origin.ToIntVector2()) : null;
                if (prefab == null || room == null)
                {
                    activeEffectsState.activeItemSummonRefused++;
                    activeEffectsState.activeItemUseRejected++;
                    RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point, ActiveItemReasonProfile,
                        prefab == null ? "the item's own spawn prefab is not an entity in this build"
                            : "the initiator is not in a resolvable room");
                    return;
                }
                if (summon != null && summon.RequireEnemiesInRoom
                    && room.GetActiveEnemiesCount(RoomHandler.ActiveEnemyType.All) == 0)
                {
                    activeEffectsState.activeItemSummonRefused++;
                    activeEffectsState.activeItemUseRejected++;
                    RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point, ActiveItemReasonProfile,
                        "the initiator's room has no enemies and the item requires one");
                    return;
                }
                activeEffectsState.pendingSummonPrefab = prefab;
                activeEffectsState.pendingSummonRoom = room;
            }
            // Profile 9 resolves its cell before the use is accepted, because "the item's own placement
            // rule finds an available cell next to that body" is part of the item's own `CanBeUsed`:
            // accepting a use whose object cannot be created would spend the item for nothing.
            if (profile == ActiveProfileRoomObject)
            {
                activeEffectsState.pendingRoomObjectCell = null;
                GameManager gmRoom = GameManager.HasInstance ? GameManager.Instance : null;
                RoomHandler room = gmRoom != null && gmRoom.Dungeon != null && gmRoom.Dungeon.data != null
                    ? gmRoom.Dungeon.data.GetAbsoluteRoomFromPosition(origin.ToIntVector2()) : null;
                IntVector2? cell = room != null
                    ? room.GetNearestAvailableCell(point, IntVector2.One, CellTypes.FLOOR) : null;
                if (room == null || !cell.HasValue)
                {
                    activeEffectsState.activeItemRoomObjectRefused++;
                    activeEffectsState.activeItemUseRejected++;
                    RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point, ActiveItemReasonProfile,
                        room == null ? "the initiator is not in a resolvable room"
                            : "the item's own placement rule finds no available cell at the reported point");
                    return;
                }
                activeEffectsState.pendingRoomObjectCell = cell.Value.ToVector2();
            }
            // Profile 10 resolves the item's own destination before the use is accepted, for the same
            // reason profile 7 does: the destination *is* the item's meaning, and the item's own room
            // preconditions are part of its own `CanBeUsed`/`DoEffect`.
            if (profile == ActiveProfileEscapeRope)
            {
                activeEffectsState.pendingRopeFrom = null;
                activeEffectsState.pendingRopeTo = null;
                activeEffectsState.activeItemRopeRule = "none";
                GameManager gmRope = GameManager.HasInstance ? GameManager.Instance : null;
                RoomHandler fromRoom = gmRope != null && gmRope.Dungeon != null && gmRope.Dungeon.data != null
                    ? gmRope.Dungeon.data.GetAbsoluteRoomFromPosition(origin.ToIntVector2()) : null;
                string refusal = RopeRefusalReason(fromRoom);
                RoomHandler toRoom = refusal == null ? ResolveRopeDestination(gmRope, fromRoom) : null;
                if (fromRoom == null || toRoom == null)
                {
                    activeEffectsState.activeItemRopeRefused++;
                    activeEffectsState.activeItemUseRejected++;
                    RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point, ActiveItemReasonProfile,
                        refusal != null ? refusal
                            : fromRoom == null ? "the initiator is not in a resolvable room"
                                : "the item's own rule resolves no destination on this floor");
                    return;
                }
                activeEffectsState.pendingRopeFrom = fromRoom;
                activeEffectsState.pendingRopeTo = toRoom;
            }
            long rateKey = ActiveItemRateKey(connection.assignedSlot, itemId, profile);
            float allowed;
            if (activeEffectsState.activeItemNextAllowed.TryGetValue(rateKey, out allowed)
                && Time.unscaledTime < allowed)
            {
                activeEffectsState.activeItemUseRejected++;
                RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point, ActiveItemReasonBusy,
                    "inside the acceptance interval", detail);
                return;
            }
            Func<byte> roomEffect = null;
            if (profile == ActiveProfileRadialControl || profile == PendingActiveItemRequest.RoomTarget)
            {
                roomEffect = ActiveItemAnswer.prepareRoomEffect(this, connection.assignedSlot, item, origin);
                if (roomEffect == null)
                {
                    activeEffectsState.activeItemUseRejected++;
                    RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point,
                        ActiveItemReasonProfile, "no eligible target or current room");
                    return;
                }
            }
            MarkActiveItemRetired(connection.assignedSlot, ordinal);
            // Reserve before callbacks. Revival and corpse blast can still prove
            // they did nothing if an earlier use took the last target.
            activeEffectsState.activeItemNextAllowed[rateKey] = Time.unscaledTime + ActiveItemMinInterval;
            bool needsTarget = profile == ActiveProfileRevive || profile == ActiveProfileCorpseBlast;
            if (!needsTarget) activeEffectsState.activeItemUseAccepted++;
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
                applied = ExecuteAuthoritativeActiveProfile(connection.assignedSlot, itemId, item, profile,
                    effectPoint, origin, ordinal, requestFlags, roomEffect, ref detail, out appliedOk);
            }
            catch (Exception error)
            {
                if (needsTarget) activeEffectsState.activeItemUseAccepted++;
                ReportActiveItemUnknown(connection, itemId, ordinal, profile, requestFlags, point,
                    "error=" + error.Message, detail);
                return;
            }
            if (needsTarget)
            {
                // Only a definite no-op is refundable. A partial failure took the unknown path above.
                if (!appliedOk)
                {
                    activeEffectsState.activeItemNextAllowed.Remove(rateKey);
                    activeEffectsState.activeItemUseRejected++;
                    RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point,
                        ActiveItemReasonProfile, profile == ActiveProfileCorpseBlast
                            ? "no eligible corpse in room" : "no eligible rescuer or revival target");
                    return;
                }
                activeEffectsState.activeItemUseAccepted++;
            }
            else if (!appliedOk)
            {
                // The profile's own preflight refused (no destination room, no cell, no prefab, no
                // direction) so nothing ran here: the request point must not be announced as the point
                // an effect used.  The activation is spent natively on the initiator's own copy, so the
                // outcome is indeterminate rather than a rejection - nothing is refunded and nothing is
                // claimed.
                ReportActiveItemUnknown(connection, itemId, ordinal, profile, requestFlags, point,
                    "the effect was not applied at any point", detail);
                return;
            }
            activeEffectsState.activeItemUseExecuted++;
            activeEffectsState.activeItemUseLast = "profile=" + profile + " item=" + itemId + " ordinal=" + ordinal + " slot="
                + connection.assignedSlot + " point=" + point + " applied=" + applied;
            LogBoth("Active-item use executed: " + activeEffectsState.activeItemUseLast);
            AnswerActiveItemUse(connection.assignedSlot, connection.incarnationId, itemId, ordinal, profile,
                requestFlags, point, detail, applied, ActiveItemResultExecuted, ActiveItemReasonNone);
            if (profile == ActiveProfileEscape)
            {
                byte destination = (byte)(pendingTeleporterResult & TeleporterDestinationMask);
                if (destination == TeleporterNextFloor || destination == TeleporterSewer || destination == TeleporterCathedral)
                {
                    GameManager manager = GameManager.Instance;
                    Pixelator.Instance.FadeToBlack(0.5f);
                    if (destination == TeleporterNextFloor) manager.DelayedLoadNextLevel(0.5f);
                    else
                    {
                        GameManager.DoMidgameSave(GlobalDungeonData.ValidTilesets.CATHEDRALGEON);
                        manager.DelayedLoadCustomLevel(0.5f, destination == TeleporterSewer ? "tt_sewer" : "tt_cathedral");
                    }
                }
            }
        }

        // One place decides what a spent activation with no provable outcome looks like: counted, recorded
        // as a terminal unknown (so its retransmission is answered indeterminate instead of being run a
        // second time), logged, and delivered through the tracked send so a refused datagram is recovered
        // by the slow re-send.  Neither a success nor a rejection is invented for it.
        private void ReportActiveItemUnknown(Peer connection, int itemId, uint ordinal, byte profile,
            byte requestFlags, Vector2 point, string detail, byte profileDetail)
        {
            activeEffectsState.activeItemUseUnknown++;
            activeEffectsState.activeItemUseIndeterminate++;
            activeEffectsState.activeItemUseLastUnknown = "profile=" + profile + " item=" + itemId + " ordinal=" + ordinal
                + " slot=" + connection.assignedSlot + " " + detail;
            if (profile == ActiveProfileGoopLine)
                RememberActiveItemAnswer(connection.assignedSlot, connection.incarnationId, itemId, ordinal,
                    profile, requestFlags, point, point, ActiveItemResultExecuted, ActiveItemReasonNone, true, profileDetail);
            else
                RememberActiveItemAnswer(connection.assignedSlot, connection.incarnationId, itemId, ordinal,
                    profile, requestFlags, point, point, ActiveItemResultExecuted, ActiveItemReasonNone, true);
            LogBoth("Active-item execution outcome is indeterminate (the damage it already dealt is still"
                + " credited and no answer claims it ran): " + activeEffectsState.activeItemUseLastUnknown);
            // The terminal unknown goes out through the same tracked delivery as every other outcome,
            // so a refused send or a lost datagram is recovered by the slow re-send and the record is
            // released as soon as its initiator confirms it received the unknown.
            Dictionary<uint, ActiveItemAnswer> unknownTable =
                ActiveItemAnswerTable(connection.assignedSlot, connection.incarnationId);
            ActiveItemAnswer unknownEntry;
            if (unknownTable.TryGetValue(ordinal, out unknownEntry))
                SendActiveItemAnswerToConsumers(unknownEntry, ordinal);
            else
                AnswerActiveItemIndeterminate(connection, itemId, ordinal, profile, point);
        }

        // The item's own reach for the profile in question, read from the same fields the native code
        // uses (never from the wire).
        private float ActiveItemReach(PlayerItem item, byte profile)
        {
            if (profile == ActiveProfileStrike || profile == ActiveProfileGoopCircle)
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
            if (profile == ActiveProfileShield || profile == ActiveProfileHeal
                || profile == ActiveProfileEscape || profile == ActiveProfileSummon
                || profile == ActiveProfileCorpseBlast || profile == ActiveProfileRevive
                || profile == ActiveProfileDrill || profile == ActiveProfileCheeseWheel)
                return ActiveItemNoReachCheck;
            return 2f;
        }

        private void RejectActiveItemUse(Peer connection, int itemId, uint ordinal, byte profile, byte flags,
            Vector2 requestPoint, byte reason, string detail, byte profileDetail = 0)
        {
            activeEffectsState.activeItemUseLastReject = "profile=" + profile + " item=" + itemId + " ordinal=" + ordinal
                + " reason=" + reason + " [" + detail + "]";
            LogBoth("Active-item use rejected: " + activeEffectsState.activeItemUseLastReject);
            AnswerActiveItemUse(connection.assignedSlot, connection.incarnationId, itemId, ordinal, profile,
                flags, requestPoint, profileDetail, requestPoint, ActiveItemResultRejected, reason);
        }
    }
}
