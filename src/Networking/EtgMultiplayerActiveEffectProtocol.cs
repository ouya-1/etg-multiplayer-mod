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
        internal sealed class PendingActiveItemRequest
        {
            public const byte RoomTarget = 15; // unknown to earlier hosts: ordinary profile refusal
            public byte lineAimLow;
            public Action<PlayerItem, byte> onExecuted;

            // Keep the legacy world start at 16..23. Bit 6 marks a 14-bit turn in the six
            // profile-local flag bits and reserved byte 27. Bit 7 remains receipt-only.
            public static bool EncodeLineAim(Vector2 aim, out byte flags, out byte low)
            {
                flags = low = 0;
                if (!IsFinite(aim.x) || !IsFinite(aim.y) || aim.sqrMagnitude < 0.0001f) return false;
                int turn = (int)Math.Round(Math.Atan2(aim.y, aim.x) * (8192.0 / Math.PI)) & 16383;
                flags = (byte)(0x40 | (turn >> 8));
                low = (byte)(turn & 255);
                return true;
            }

            public static bool ResolveLineAim(byte flags, byte low, Vector2 start, Vector2 origin,
                out Vector2 aim)
            {
                if ((flags & 0x40) != 0)
                {
                    double angle = (((flags & 63) << 8) | low) * (Math.PI / 8192.0);
                    aim = new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle));
                    return true;
                }
                // Old clients sent only a start point. Never take this path for marked requests.
                aim = start - origin;
                float length = aim.magnitude;
                if (flags != 0 || low != 0 || !IsFinite(length) || length < 0.01f) return false;
                aim = aim / length;
                return true;
            }

            public int itemId;
            public uint ordinal;
            public byte profile;
            public Vector2 point;
            // Profile 11: the initiator's own two synergy answers (see `ActiveItemRequestFlagsOffset`).
            public byte flags;
            public int attempts;
            public float nextAttemptAt;
            public float retryInterval = ActiveItemRetryInterval;
            public float deadline;
            public bool waitingForOrdinal;
            public bool releasedFromQueue;
            public bool overtaken;
            public float retireUnprovenAt;
            // One retirement window of settlement-only snapshots. Never retried or used
            // to block a new activation. Move the cooldown out of the live movement map.
            public const int LateCapacity = 64;
            public TeleporterUse lateEscape;
            // Lease-end controls reuse an existing ordinal and never advance retirement.
            public bool IsActivation
            {
                get
                {
                    return !(profile == ActiveProfileShield && flags == ActiveItemRequestFlagsShieldEnded)
                        && !(profile == ActiveProfileCheeseWheel && flags == ActiveItemRequestFlagsCheeseEnded);
                }
            }
            // Set when the authority answered that it had not admitted the activation yet.  A deferral is
            // backpressure, not an outcome: the item was already consumed natively on this machine, so the
            // request keeps retrying until a real outcome (or the session ends) instead of expiring with
            // its visible effect lost.
            public bool deferred;
            public int lastDeferredAttempt = -1;
            public bool replacedLocalEffect;
            public PendingActiveUseBatch useBatch;
        }

        internal sealed class PendingActiveUseBatch
        {
            // Use the actual item, never its pickup ID. Removed on confirmation, cancellation,
            // drop/destruction or world/binding reset. No armed batch is itself a pending request.
            public static readonly Dictionary<PlayerItem, PendingActiveUseBatch> armed =
                new Dictionary<PlayerItem, PendingActiveUseBatch>();

            public static PendingActiveUseBatch Capture(PlayerItem item)
            {
                return new PendingActiveUseBatch {
                    itemRef = item, itemId = item.PickupObjectId, preUses = item.numberOfUses,
                    preRoomCooldown = item.CurrentRoomCooldown, preTimeCooldown = item.CurrentTimeCooldown,
                    preDamageCooldown = item.CurrentDamageCooldown
                };
            }

            public static PendingActiveUseBatch Begin(PlayerItem item)
            {
                PendingActiveUseBatch batch;
                if (!armed.TryGetValue(item, out batch)) return Capture(item);
                armed.Remove(item);
                return batch;
            }

            // Only a new submission, not a failed CanBeUsed check, supersedes an
            // earlier spend. Parts of the same native use share one rollback decision.
            public static void Supersede(List<PendingActiveItemRequest> requests, PlayerItem item,
                PendingActiveUseBatch current)
            {
                foreach (PendingActiveItemRequest request in requests)
                {
                    PendingActiveUseBatch prior = request.useBatch;
                    if (prior != null && prior != current && ReferenceEquals(prior.itemRef, item))
                        prior.superseded = true;
                }
            }

            // Indeterminate is terminal but is not evidence of non-execution.
            public bool Settle(bool definitelyRejected)
            {
                if (remainingPending <= 0) return false;
                if (!definitelyRejected) anyExecuted = true;
                remainingPending--;
                if (remainingPending != 0 || anyExecuted || rolledBack || superseded) return false;
                rolledBack = true;
                return true;
            }

            public PlayerItem itemRef;
            public int itemId;
            public int preUses;
            public int preRoomCooldown;
            public float preTimeCooldown;
            public float preDamageCooldown;
            public bool destroyedByThisUse;
            public int remainingPending;
            public bool anyExecuted;
            public bool rolledBack;
            public bool superseded;
        }

        // Retransmission is what makes the suppressed local effect safe: the owner consumed the item
        // natively already, so a request lost silently would be an item spent with nothing in the
        // world.  The host answers duplicates by re-announcing the executed point, never by
        // executing it twice.
        private void SendActiveItemRequest(PendingActiveItemRequest pending)
        {
            bool firstSend = pending.attempts == 0 && !pending.deferred;
            bool blocked = recoveryRuntimeEnabled
                && ((firstSend && ClientRecoveryBlocked) || pending.ordinal > DurableActiveItemOrdinal());
            // Queued releases must stay within 63 of every pending activation, even
            // before its first retry. Remember released requests so a fresh submission
            // just after the queue drains cannot push one out of the window either.
            bool waitingForWindow = false;
            if (!blocked && firstSend && pending.IsActivation)
            {
                foreach (PendingActiveItemRequest earlier in activeEffectsState.activeItemPending)
                {
                    if (ReferenceEquals(earlier, pending)) break;
                    if (!earlier.IsActivation || earlier.ordinal >= pending.ordinal) continue;
                    // Retain the fast-burst grace only for two immediate submissions.
                    bool unresolved = pending.waitingForOrdinal || earlier.releasedFromQueue
                        || earlier.onExecuted != null || earlier.deferred || earlier.overtaken
                        || earlier.attempts >= ActiveItemMaxAttempts || Time.unscaledTime >= earlier.deadline;
                    if (earlier.waitingForOrdinal || (unresolved && pending.ordinal - earlier.ordinal >= 64u))
                    {
                        waitingForWindow = true;
                        break;
                    }
                }
            }
            if (blocked || waitingForWindow)
            {
                if (firstSend && !pending.waitingForOrdinal)
                {
                    pending.waitingForOrdinal = true;
                    LogBoth((waitingForWindow ? "Active-item request waiting for an earlier ordinal: ordinal "
                        : "Active-item request waiting for recovery or a durable ordinal reservation: ordinal ") + pending.ordinal);
                }
                // Recheck only the head on tick. A real outcome may have opened the
                // window immediately; durable reservation polling stays rate limited.
                pending.nextAttemptAt = Time.unscaledTime + (blocked ? ActiveItemAnswerResendInterval : 0f);
                return;
            }
            if (pending.waitingForOrdinal)
            {
                pending.waitingForOrdinal = false;
                pending.releasedFromQueue = true;
                pending.deadline = Time.unscaledTime + ActiveItemGiveUpSeconds;
            }
            pending.attempts++;
            pending.nextAttemptAt = Time.unscaledTime + pending.retryInterval;
            activeEffectsState.activeItemUseSent++;
            if (!HasManualPeer)
            {
                activeEffectsState.activeUseLedger.RecordInvalidUse();
                activeEffectsState.activeItemPending.Remove(pending);
                LogBoth("Active-item use profile=" + pending.profile + " item=" + pending.itemId
                    + " dropped: no host connection");
                return;
            }
            byte[] packet = BuildActiveItemRequest(pending);
            if (packet == null)
            {
                activeEffectsState.activeUseLedger.RecordInvalidUse();
                activeEffectsState.activeItemPending.Remove(pending);
                LogBoth("Active-item request dropped: no wire ID for local item " + pending.itemId);
                return;
            }
            if (pending.profile == ActiveProfileGoopLine) packet[27] = pending.lineAimLow;
            activeEffectsState.activeUseLedger.RecordRequest(packet);
            SendWorldPacket(packet, manualPeer);
            if (pending.attempts == 1)
                LogBoth("Active-item request sent profile=" + pending.profile + " item=" + pending.itemId
                    + " ordinal=" + pending.ordinal + " point=" + pending.point);
        }

        // Diagnostic hook for the fixture: the submission whose loss would spend a client's item
        // without anything happening in the world is retransmitted on purpose, so the host's
        // exactly-once answer can be measured instead of assumed.  profile 0 means "the newest
        // request of any profile".
        public void ResendLastActiveItemRequestForTest(int copies)
        {
            ResendActiveItemRequestForTest(copies, 0);
        }

        public void ResendActiveItemRequestForTest(int copies, byte profile)
        {
            if (!IsClient || !HasManualPeer) return;
            byte[] request = null;
            if (profile == 0)
            {
                for (int i = activeEffectsState.lastActiveItemRequestByProfile.Length - 1; i >= 0; i--)
                    if (activeEffectsState.lastActiveItemRequestByProfile[i] != null) { request = activeEffectsState.lastActiveItemRequestByProfile[i]; break; }
            }
            else if (profile < activeEffectsState.lastActiveItemRequestByProfile.Length)
                request = activeEffectsState.lastActiveItemRequestByProfile[profile];
            if (request == null) return;
            for (int i = 0; i < copies; i++) SendWorldPacket(request, manualPeer);
            LogBoth("Active-item request profile=" + profile + " retransmitted " + copies
                + " times for the exactly-once test");
        }

        private int ActiveItemWireId(int localId)
        {
            return pickupWireMap != null ? pickupWireMap.ToWirePickupId(localId) : -1;
        }

        private PlayerItem ReadActiveItem(int wireId)
        {
            int localId = pickupWireMap != null ? pickupWireMap.FromWirePickupId(wireId) : -1;
            if (localId < 0) return null;
            try { return PickupObjectDatabase.GetById(localId) as PlayerItem; }
            catch (Exception) { return null; }
        }

        private byte[] BuildActiveItemRequest(PendingActiveItemRequest pending)
        {
            int wireId = ActiveItemWireId(pending.itemId);
            if (wireId < 0) return null;
            byte[] packet = new byte[ActiveItemUseDatagramSize];
            ActiveEffectWord word = new ActiveEffectWord { U32 = unchecked((uint)Magic) };
            word.Put(packet, 0);
            packet[4] = MsgActiveItemUse;
            packet[5] = mySlot;
            packet[6] = 0;
            packet[7] = ProtocolRevision;
            word.I32 = wireId;
            word.Put(packet, 8);
            word.U32 = pending.ordinal;
            word.Put(packet, 12);
            word.F32 = pending.point.x;
            word.Put(packet, 16);
            word.F32 = pending.point.y;
            word.Put(packet, 20);
            packet[ActiveItemProfileOffset] = pending.profile;
            packet[ActiveItemRequestFlagsOffset] = pending.flags;
            if (pending.profile < activeEffectsState.lastActiveItemRequestByProfile.Length)
                activeEffectsState.lastActiveItemRequestByProfile[pending.profile] = packet;
            return packet;
        }

        // The receipt the initiator sends back for an accepted result.  It reuses the request opcode and
        // the accepted ordinal together with the receipt flag: an authority that does not know the flag
        // sees an ordinal at or below its watermark and only re-sends the recorded answer, so a receipt
        // can never be executed as a second activation.  `packet[6]` says what is being confirmed: 1 the
        // shared result was applied here, 2 a terminal unknown was received, 3 a definite rejection
        // was received. Nothing is ever confirmed before it happened.
        private void SendActiveItemReceipt(PendingActiveItemRequest pending, byte kind)
        {
            if (!IsClient || !HasManualPeer) return;
            byte[] packet = BuildActiveItemRequest(pending);
            if (packet == null) return;
            packet[ActiveItemRequestFlagsOffset] = (byte)(pending.flags | ActiveItemRequestFlagsReceipt);
            packet[6] = kind;
            if (pending.profile == ActiveProfileGoopLine) packet[27] = pending.lineAimLow;
            // Byte 25 names the result's owner.  A request never used it, so an authority that does not
            // know the receipt flag reads exactly the request it always read.
            packet[25] = (byte)mySlot;
            activeEffectsState.activeUseLedger.RecordRequest(packet);
            if (!RememberActiveItemAck(mySlot, pending.ordinal, packet)) return;
            SendWorldPacket(packet, manualPeer);
            activeEffectsState.activeItemAnswerConfirmationsSent++;
        }

        // A process that has to apply the shared half of somebody else's result confirms that result too:
        // the authority keeps the record until every consumer that still exists has confirmed, so a
        // refused first delivery is recovered instead of the record being released too early.
        private void SendActiveItemConsumerReceipt(PendingActiveItemRequest shared, int ownerSlot, byte kind)
        {
            if (!IsClient || !HasManualPeer) return;
            byte[] packet = BuildActiveItemRequest(shared);
            if (packet == null) return;
            packet[ActiveItemRequestFlagsOffset] = (byte)(shared.flags | ActiveItemRequestFlagsReceipt);
            packet[6] = kind;
            packet[25] = (byte)ownerSlot;
            activeEffectsState.activeUseLedger.RecordRequest(packet);
            if (!RememberActiveItemAck(ownerSlot, shared.ordinal, packet)) return;
            SendWorldPacket(packet, manualPeer);
            activeEffectsState.activeItemAnswerConfirmationsSent++;
        }

        // The receipts this process sent, keyed by the result's owner slot and ordinal: an answer that
        // arrives again is confirmed from these bytes (for its owner) instead of being applied twice.
        private byte[] ActiveItemAckLookup(int ownerSlot, uint ordinal)
        {
            Dictionary<uint, byte[]> table;
            if (!activeEffectsState.activeItemAckPackets.TryGetValue(ownerSlot, out table)) return null;
            byte[] packet;
            return table.TryGetValue(ordinal, out packet) ? packet : null;
        }

        // The first receipt for an ordinal is the one repeated forever (the same bytes), and the ring is
        // bounded per owner: a replay of a result that old cannot be produced by the authority either,
        // because its own record of that ordinal is gone.
        private bool RememberActiveItemAck(int ownerSlot, uint ordinal, byte[] packet)
        {
            Dictionary<uint, byte[]> table;
            if (!activeEffectsState.activeItemAckPackets.TryGetValue(ownerSlot, out table))
            {
                table = new Dictionary<uint, byte[]>();
                activeEffectsState.activeItemAckPackets[ownerSlot] = table;
            }
            if (table.ContainsKey(ordinal)) return false;
            table[ordinal] = packet;
            Queue<uint> order;
            if (!activeEffectsState.activeItemAckOrder.TryGetValue(ownerSlot, out order))
            {
                order = new Queue<uint>();
                activeEffectsState.activeItemAckOrder[ownerSlot] = order;
            }
            order.Enqueue(ordinal);
            while (order.Count > ActiveItemAckCapacityPerSlot)
            {
                uint oldest = order.Dequeue();
                table.Remove(oldest);
                activeEffectsState.activeItemAckReclaims++;
            }
            return true;
        }

        private void TickActiveItemRequests(float dt)
        {
            // Only the host tick drives scheduled recovery; admission pressure cannot refill its quota.
            if (!IsClient)
            {
                activeEffectsState.activeUseLedger.EndBatch();
                if (activeEffectsState.activeItemPending.Count > 0) activeEffectsState.activeItemPending.Clear();
                if (activeEffectsState.activeItemLate.Count > 0) activeEffectsState.activeItemLate.Clear();
                if (teleporterUses.Count > 0) teleporterUses.Clear();
                if (hosting)
                {
                    ResendUnconfirmedActiveItemAnswers(Time.unscaledTime);
                    // A consumer whose slot provably changed hands has retired its requirement; the record
                    // is re-evaluated here so it can be reclaimed without waiting for another receipt.
                    foreach (Dictionary<uint, ActiveItemAnswer> table in activeEffectsState.activeItemAnswers.Values)
                    {
                        foreach (KeyValuePair<uint, ActiveItemAnswer> pair in table)
                        {
                            if (pair.Value.confirmed || !IsActiveItemAnswerSettled(pair.Value)) continue;
                            pair.Value.confirmed = true;
                            activeEffectsState.activeItemAnswerConfirmed++;
                            LogBoth("Active-item result settled with no consumer left to confirm it: ordinal "
                                + pair.Key);
                        }
                    }
                }
                return;
            }
            if (activeEffectsState.activeItemPending.Count == 0) return;
            float now = Time.unscaledTime;
            PendingActiveItemRequest firstWaiter = null;
            for (int i = 0; i < activeEffectsState.activeItemPending.Count; i++)
            {
                PendingActiveItemRequest pending = activeEffectsState.activeItemPending[i];
                if (pending.waitingForOrdinal)
                {
                    if (firstWaiter == null) firstWaiter = pending;
                    continue;
                }
                if (pending.retireUnprovenAt > 0f && now >= pending.retireUnprovenAt)
                {
                    // Silence ends retransmission, not settlement. Do not spend space
                    // on purely additive effects that can use the ordinary late path.
                    activeEffectsState.activeItemPending.RemoveAt(i--);
                    if (pending.useBatch == activeEffectsState.activeItemUseInFlightBatch) activeEffectsState.activeUseLedger.EndBatch();
                    if (pending.profile == ActiveProfileEscape)
                    {
                        teleporterUses.TryGetValue(pending.ordinal, out pending.lateEscape);
                        teleporterUses.Remove(pending.ordinal);
                    }
                    if (pending.useBatch != null || pending.lateEscape != null || pending.profile == ActiveProfileGoopLine)
                    {
                        if (activeEffectsState.activeItemLate.Count == PendingActiveItemRequest.LateCapacity)
                        {
                            // An evicted part is unknown: its siblings cannot prove a refund.
                            PendingActiveUseBatch oldest = activeEffectsState.activeItemLate[0].useBatch;
                            if (oldest != null) oldest.Settle(false);
                            activeEffectsState.activeItemLate.RemoveAt(0);
                        }
                        activeEffectsState.activeItemLate.Add(pending);
                    }
                    activeEffectsState.activeItemUseAbandoned++;
                    continue;
                }
                if (!pending.deferred
                    && (now >= pending.deadline || pending.attempts >= ActiveItemMaxAttempts))
                {
                    // No age-only expiry: capacity backpressure or silence alone must
                    // never drop an activation still admissible inside the host window.
                    pending.deferred = true;
                    pending.attempts = 0;
                    pending.retryInterval = ActiveItemAnswerResendInterval;
                    pending.nextAttemptAt = now + pending.retryInterval;
                    pending.deadline = now + ActiveItemGiveUpSeconds;
                    activeEffectsState.activeItemUseUnresolved++;
                    LogBoth("Active-item request is unresolved after the fast retry budget profile="
                        + pending.profile + " item=" + pending.itemId + " ordinal=" + pending.ordinal
                        + " (kept pending; the native consumption already happened)");
                    continue;
                }
            }
            // Walk from the last stopping point, not always the newest eight entries. Preserve
            // one place for durable-ordinal waiters, whose first sends must stay in order.
            int budget = ActiveItemRetryQuota;
            for (int left = activeEffectsState.activeItemPending.Count; left > 0 && budget > 0 && activeEffectsState.activeItemPending.Count > 0; left--)
            {
                // Keep the existing reverse retry order, resuming where this tick's quota ran out.
                int retryIndex = activeEffectsState.activeUseLedger.NextRetryIndex(activeEffectsState.activeItemPending.Count);
                PendingActiveItemRequest pending = activeEffectsState.activeItemPending[retryIndex];
                if (!pending.waitingForOrdinal && now >= pending.nextAttemptAt)
                {
                    if (budget == 1 && firstWaiter != null)
                    {
                        // Offer the final slot to the FIFO head. A closed window or a
                        // durable poll sends nothing, so this due retry keeps the slot.
                        if (now >= firstWaiter.nextAttemptAt) SendActiveItemRequest(firstWaiter);
                        if (!firstWaiter.waitingForOrdinal)
                        {
                            activeEffectsState.activeUseLedger.DeferRetry(); // resume with the displaced retry
                            return;
                        }
                        firstWaiter = null;
                    }
                    SendActiveItemRequest(pending);
                    budget--;
                }
            }
            if (firstWaiter == null) return;
            for (int index = 0; index < activeEffectsState.activeItemPending.Count && budget > 0;)
            {
                PendingActiveItemRequest pending = activeEffectsState.activeItemPending[index];
                if (pending.waitingForOrdinal)
                {
                    if (now < pending.nextAttemptAt) break;
                    SendActiveItemRequest(pending);
                    budget--;
                    if (pending.waitingForOrdinal) break;
                }
                if (index < activeEffectsState.activeItemPending.Count && ReferenceEquals(activeEffectsState.activeItemPending[index], pending)) index++;
            }
        }

        // ---- host side ----

        // A receipt claims something about a *recorded* result, so it is verified before it releases
        // anything.  It names the result's initiator (`packet[25]`), the kind of claim (`packet[6]`:
        // 1 = the sender applied the shared result, 2 = the sender received the terminal unknown,
        // 3 = the owner received a definite rejection. It must agree with the record's item, profile,
        // request point and request flags. A receipt
        // about another activation, an ordinal that was never recorded, a kind the record does not have,
        // a stale world generation, or a sender that is not one of this activation's consumers can never
        // confirm a legitimate result - each of those is counted as a rejected confirmation.
        private void HandleActiveItemAnswerConfirmation(Peer connection, byte[] packet, int itemId,
            uint ordinal, Vector2 point, byte profile, byte requestFlags)
        {
            int ownerSlot = packet[25];
            Peer owner;
            Guid incarnation;
            if (ownerSlot == 0 && profile == ActiveProfileHeal)
                incarnation = EnsureLocalIncarnation();
            else if (TryPeerBySlot(ownerSlot, out owner))
                incarnation = owner.incarnationId;
            else
            {
                activeEffectsState.activeItemAckRejected++;
                return;
            }
            // A delayed receipt is a lookup, never an admission or a slot rebind.
            Guid boundOwner;
            Dictionary<uint, ActiveItemAnswer> table;
            ActiveItemAnswer entry;
            if (!activeEffectsState.activeItemAnswerIncarnation.TryGetValue(ownerSlot, out boundOwner) || boundOwner != incarnation
                || !activeEffectsState.activeItemAnswers.TryGetValue(incarnation, out table)
                || !table.TryGetValue(ordinal, out entry) || entry.ownerSlot != ownerSlot
                || entry.generation != activeEffectsState.activeItemAnswerGeneration)
            {
                activeEffectsState.activeItemAckRejected++;
                if (verboseLogs) LogBoth("Active-item receipt rejected: ordinal " + ordinal
                    + " is not a recorded result of slot " + ownerSlot);
                return;
            }
            // A receipt echoes the fields it really saw: the initiator repeats its own request (the
            // request point), a consumer only ever saw the answer (the applied point).  Both name this
            // activation; anything else is a claim about a different one.
            bool namesTheRequestPoint = entry.requestPoint.x == point.x && entry.requestPoint.y == point.y;
            bool namesTheAppliedPoint = entry.appliedPoint.x == point.x && entry.appliedPoint.y == point.y;
            if (entry.itemId != itemId || entry.profile != profile
                || (profile == ActiveProfileGoopLine && entry.packet[27] != packet[27])
                || (!namesTheRequestPoint && !namesTheAppliedPoint)
                || (entry.flags & ~ActiveItemRequestFlagsReceipt)
                    != (requestFlags & ~ActiveItemRequestFlagsReceipt))
            {
                activeEffectsState.activeItemAckRejected++;
                LogBoth("Active-item receipt rejected: it does not describe the recorded activation, ordinal "
                    + ordinal + " slot " + ownerSlot);
                return;
            }
            if (!entry.consumers.Contains(connection.assignedSlot))
            {
                activeEffectsState.activeItemAckRejected++;
                LogBoth("Active-item receipt rejected: slot " + connection.assignedSlot
                    + " is not a consumer of ordinal " + ordinal);
                return;
            }
            // The receipt is only worth anything from the identity that was recorded as that seat's
            // consumer: a replacement connection on the same slot cannot confirm the result the process
            // before it was supposed to apply.
            Guid boundConsumer;
            if (entry.consumerIncarnations.TryGetValue(connection.assignedSlot, out boundConsumer)
                && connection.incarnationId != boundConsumer)
            {
                activeEffectsState.activeItemAckRejected++;
                LogBoth("Active-item receipt rejected: slot " + connection.assignedSlot
                    + " is a different process than the one bound to ordinal " + ordinal);
                return;
            }
            byte kind = packet[6];
            if (kind == 2)
            {
                // "I received a terminal unknown."  Only the initiator can say this, and only about an
                // outcome that really is unknown: it never claims the effect ran.
                if (!entry.unknown || connection.assignedSlot != ownerSlot)
                {
                    activeEffectsState.activeItemAckRejected++;
                    return;
                }
                if (entry.unknownAcked) return;
                entry.unknownAcked = true;
            }
            else if (kind == ActiveItemReceiptRejected)
            {
                // Only the owner can acknowledge a definite rejection; no effect is claimed.
                if (entry.unknown || entry.result != ActiveItemResultRejected
                    || entry.reason < ActiveItemReasonUnknownItem || entry.reason > ActiveItemReasonProfile
                    || connection.assignedSlot != ownerSlot)
                {
                    activeEffectsState.activeItemAckRejected++;
                    return;
                }
                entry.ownerAcked = true;
                if (!entry.acked.Add(connection.assignedSlot)) return;
            }
            else if (kind == 1)
            {
                if (entry.unknown || entry.result != ActiveItemResultExecuted)
                {
                    activeEffectsState.activeItemAckRejected++;
                    return;
                }
                if (connection.assignedSlot == ownerSlot) entry.ownerAcked = true;
                // A duplicate receipt is a no-op, not a second release.
                if (!entry.acked.Add(connection.assignedSlot)) return;
            }
            else
            {
                // Only the three defined kinds may release anything: an unknown kind is a claim about
                // nothing, so it is rejected instead of being read as "applied".
                activeEffectsState.activeItemAckRejected++;
                LogBoth("Active-item receipt rejected: unknown kind " + kind + " for ordinal " + ordinal);
                return;
            }
            entry.nextResendAt = Time.unscaledTime + ActiveItemAnswerResendInterval;
            activeEffectsState.activeItemAnswerAcknowledgements++;
            LogBoth("Active-item result confirmed by slot " + connection.assignedSlot + " (kind=" + kind
                + "): ordinal " + ordinal + " owner=" + ownerSlot);
            if (!entry.confirmed && IsActiveItemAnswerSettled(entry))
            {
                entry.confirmed = true;
                activeEffectsState.activeItemAnswerConfirmed++;
                LogBoth("Active-item result settled and reclaimable: ordinal " + ordinal
                    + " slot " + ownerSlot);
            }
        }

        private void SendActiveItemUsed(Peer recipient, int itemId, uint ordinal, byte profile, Vector2 point,
            byte result, byte reason)
        {
            byte[] packet = BuildActiveItemUsedPacket(recipient.assignedSlot, itemId, ordinal, profile,
                point, result, reason);
            if (packet == null) return;
            foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
            {
                if (!ReferenceEquals(pair.Value, recipient)) continue;
                TrySendWorldPacketToPeer(packet, pair.Key);
                return;
            }
        }

        // One activation answer as bytes.  Recorded answers are replayed from these very bytes, so a
        // retransmission cannot differ from the answer that was already sent.
        private byte[] BuildActiveItemUsedPacket(int slot, int itemId, uint ordinal, byte profile, Vector2 point,
            byte result, byte reason)
        {
            int wireId = ActiveItemWireId(itemId);
            if (wireId < 0) return null;
            byte[] packet = new byte[ActiveItemUseDatagramSize];
            ActiveEffectWord word = new ActiveEffectWord { U32 = unchecked((uint)Magic) };
            word.Put(packet, 0);
            packet[4] = MsgActiveItemUsed;
            packet[5] = result;
            packet[6] = reason;
            packet[7] = ProtocolRevision;
            // A shared result names the activation's owner in the first
            // reserved byte: a receiver has to key its own once-per-activation application by
            // (initiator, ordinal) and two peers can both start their own ordinals at one.
            packet[25] = (byte)slot;
            word.I32 = wireId;
            word.Put(packet, 8);
            word.U32 = ordinal;
            word.Put(packet, 12);
            word.F32 = point.x;
            word.Put(packet, 16);
            word.F32 = point.y;
            word.Put(packet, 20);
            packet[ActiveItemProfileOffset] = profile;
            return packet;
        }

        // ---- receiver side ----

        private void HandleActiveItemUsed(byte[] packet)
        {
            if (!sessionStarted || !IsClient || packet == null || packet.Length != ActiveItemUseDatagramSize) return;
            // Do not settle a pending use (or run a special result) on an invalid answer.
            float x = BitConverter.ToSingle(packet, 16), y = BitConverter.ToSingle(packet, 20);
            if (packet[4] != MsgActiveItemUsed || packet[7] != ProtocolRevision
                || packet[25] > MaxPeers || (packet[25] == 0 && packet[ActiveItemProfileOffset] != ActiveProfileHeal)
                || BitConverter.ToUInt32(packet, 12) == 0 || !IsFinite(x) || !IsFinite(y)
                || (packet[5] == ActiveItemResultExecuted ? packet[6] != ActiveItemReasonNone
                    : packet[5] != ActiveItemResultRejected || packet[6] < ActiveItemReasonUnknownItem
                        || packet[6] > ActiveItemReasonIndeterminate))
            {
                activeEffectsState.activeUseLedger.RecordInvalidUse();
                return;
            }
            int wireId = BitConverter.ToInt32(packet, 8);
            PlayerItem item = ReadActiveItem(wireId);
            if (item == null) { activeEffectsState.activeUseLedger.RecordInvalidUse(); return; }
            int itemId = item.PickupObjectId;
            uint ordinal = BitConverter.ToUInt32(packet, 12);
            byte profile = packet[ActiveItemProfileOffset];
            bool oldOwnResult = IsClient && mySlot != 0 && packet[25] == mySlot && ordinal <= activeEffectsState.activeItemRestoredOrdinal;
            if (HandleActiveItemShieldEndResult(packet, itemId, ordinal, profile)) return;
            if (HandleActiveItemCheeseEndResult(packet, itemId, ordinal, profile)) return;
            TeleporterPrototypeItem teleporter = item as TeleporterPrototypeItem;
            if (profile == ActiveProfileEscape && teleporter == null && packet[5] == ActiveItemResultExecuted) return;
            if (profile == ActiveProfileEscape && packet[27] == TeleporterFlash)
            {
                if (oldOwnResult || !IsClient || packet[25] != mySlot || packet[5] != ActiveItemResultExecuted) return;
                ulong key = ActiveItemHealKey(mySlot, ordinal);
                if (teleporterFlashApplied.Contains(key)) return;
                Pixelator.Instance.FadeToColor(0.25f, Color.white, true);
                teleporterFlashApplied.Add(key);
                if (teleporterFlashApplied.Count > ActiveItemHealKeyCapacity) teleporterFlashApplied.RemoveAt(0);
                return;
            }
            bool ordinaryRejection = packet[5] == ActiveItemResultRejected
                && packet[6] >= ActiveItemReasonUnknownItem && packet[6] <= ActiveItemReasonProfile;
            // Shared answers reach other peers, but only the named owner may retire a pending
            // request: byte 25 is the slot the
            // authority wrote from its own view of the requesting connection.  Without that check a
            // foreign activation that happens to carry the same item and the same ordinal - and two
            // peers really do both start at one - retired a request that had never been answered, so
            // an owner whose request was lost stopped retransmitting and its item was consumed with
            // no world effect at all.
            // The confirmation this process owes for the result below is sent only after the result has
            // really been dealt with locally: `ackFrom` is the request whose fields name it, and the
            // label at the end of the apply section is where a receipt that says "applied" is allowed to
            // exist.  A result this process cannot apply right now is simply never confirmed - the
            // authority's own per-frame re-send is what brings it back.
            bool ackPending = false;
            PendingActiveItemRequest ackFrom = null;
            int ackOwnerSlot = 0;
            if (IsClient)
            {
                // A result this process already received, applied and confirmed - only its receipt was
                // lost.  It is confirmed again from the recorded bytes and nothing is applied twice;
                // this is what lets an authority release a record whose confirmation never arrived.  The
                // recorded receipt is only repeated when the replayed packet really describes it: a
                // reused ordinal carrying another activation is never confirmed from an old receipt.
                if (packet[25] > 0 || profile == ActiveProfileHeal)
                {
                    byte[] replayedReceipt = ActiveItemAckLookup(packet[25], ordinal);
                    if (replayedReceipt != null)
                    {
                        byte expectedKind = packet[5] == ActiveItemResultExecuted ? (byte)1
                            : ordinaryRejection ? ActiveItemReceiptRejected
                            : packet[5] == ActiveItemResultRejected && packet[6] == ActiveItemReasonIndeterminate
                                ? (byte)2 : (byte)0;
                        bool namesThisResult = BitConverter.ToInt32(replayedReceipt, 8) == wireId
                            && replayedReceipt[ActiveItemProfileOffset] == profile
                            && replayedReceipt[6] == expectedKind
                            && (replayedReceipt[ActiveItemRequestFlagsOffset] & ~ActiveItemRequestFlagsReceipt)
                                == packet[ActiveItemRequestFlagsOffset]
                            && (profile != ActiveProfileGoopLine || replayedReceipt[27] == packet[27])
                            && replayedReceipt[25] == packet[25];
                        if (namesThisResult)
                        {
                            if (HasManualPeer)
                            {
                                SendWorldPacket(replayedReceipt, manualPeer);
                                activeEffectsState.activeItemAnswerReacks++;
                                if (verboseLogs) LogBoth("Active-item result of ordinal " + ordinal
                                    + " was already confirmed; the receipt is sent again");
                            }
                            return;
                        }
                        // A conflicting replay is not a new activation. In particular, it
                        // must not fall through to a second shared effect or presentation.
                        activeEffectsState.activeUseLedger.RecordInvalidUse();
                        return;
                    }
                }
                if (oldOwnResult) return;
                // A lost drill receipt can be replayed after the room has closed.
                // Only the first application still needs proof of local entry.
                if (profile == ActiveProfileDrill && packet[5] == ActiveItemResultExecuted)
                {
                    bool entered = false;
                    foreach (DrillTransitionContext context in drillClientRooms.Values)
                        if (context.LocalEntered && context.OriginalChestPosition == new Vector2(x, y))
                        {
                            entered = true;
                            break;
                        }
                    if (!entered) return;
                }
                bool terminal = ordinaryRejection || packet[5] == ActiveItemResultExecuted
                    || (packet[5] == ActiveItemResultRejected && packet[6] == ActiveItemReasonIndeterminate);
                int liveCount = packet[25] != (byte)mySlot ? 0 : activeEffectsState.activeItemPending.Count;
                int lateCount = packet[25] != (byte)mySlot ? 0 : activeEffectsState.activeItemLate.Count;
                bool matchedNewer = false;
                // Retired snapshots share the terminal path, but never restart a retry
                // or advance the retirement window a second time.
                for (int i = liveCount + lateCount - 1; i >= 0; i--)
                {
                    bool retired = i >= liveCount;
                    PendingActiveItemRequest pending = retired ? activeEffectsState.activeItemLate[i - liveCount] : activeEffectsState.activeItemPending[i];
                    if (!pending.IsActivation) continue;
                    // Even if Deferred itself was lost, a matched response to a later
                    // submission exposes older holes. Do not change their retry cadence.
                    if (matchedNewer && pending.ordinal < ordinal)
                    {
                        pending.overtaken = true;
                        // A fast burst may already be on the wire before the first reply.
                        // Only a matched terminal outcome proves the host advanced its
                        // watermark. Give recorded answers a final, non-sliding replay grace.
                        if (ordinal - pending.ordinal >= 64u && !pending.waitingForOrdinal
                            && pending.retireUnprovenAt == 0f && terminal)
                            pending.retireUnprovenAt = Time.unscaledTime + ActiveItemGiveUpSeconds;
                    }
                    if (pending.ordinal != ordinal) continue;
                    // A mismatched answer must not fall through to a synthetic late
                    // receipt. Deferred carries no aim; every terminal line result does.
                    if (pending.itemId != itemId || pending.profile != profile) return;
                    if (terminal && (packet[ActiveItemRequestFlagsOffset] != pending.flags
                        || (profile == ActiveProfileGoopLine && packet[27] != pending.lineAimLow)))
                        return;
                    if (!terminal && (retired || packet[5] != ActiveItemResultRejected
                        || packet[6] != ActiveItemReasonDeferred)) return;
                    matchedNewer = !retired;
                    // The result contract: `Deferred` is not an outcome - the authority has not admitted
                    // the activation yet - so the pending stays and keeps retrying (the authority answers
                    // again once the record has room).  `Indeterminate` is terminal: the authority cannot
                    // stand behind what happened, so nothing is applied, nothing is refunded and the
                    // request is never replayed.
                    if (packet[5] == ActiveItemResultRejected && packet[6] == ActiveItemReasonDeferred)
                    {
                        // A repeated deferral of the same attempt neither restores the fast
                        // budget nor postpones that retry forever. Stagger consecutive ordinals.
                        pending.deferred = true;
                        if (pending.lastDeferredAttempt != pending.attempts)
                        {
                            pending.lastDeferredAttempt = pending.attempts;
                            float slow = ActiveItemAnswerResendInterval + (pending.ordinal & 7u) * 0.0625f;
                            pending.retryInterval = Math.Max(pending.retryInterval, slow);
                            pending.nextAttemptAt = Math.Max(pending.nextAttemptAt,
                                Time.unscaledTime + pending.retryInterval);
                        }
                        activeEffectsState.activeItemUseDeferredAnswers++;
                        LogBoth("Active-item request deferred by the authority (kept pending) profile="
                            + pending.profile + " item=" + itemId + " ordinal=" + ordinal);
                        continue;
                    }
                    if (packet[5] == ActiveItemResultRejected && packet[6] == ActiveItemReasonIndeterminate)
                    {
                        activeEffectsState.activeItemUseIndeterminateAnswers++;
                        LogBoth("Active-item request answered indeterminate profile=" + pending.profile
                            + " item=" + itemId + " ordinal=" + ordinal
                            + " (no application, no refund, no replay)");
                    }
                    if (retired)
                    {
                        activeEffectsState.activeItemLate.RemoveAt(i - liveCount);
                        if (packet[5] == ActiveItemResultExecuted && pending.lateEscape != null
                            && (pending.useBatch == null || !pending.useBatch.superseded))
                            teleporterUses[ordinal] = pending.lateEscape;
                    }
                    else activeEffectsState.activeItemPending.RemoveAt(i);
                    if (profile == ActiveProfileEscape && packet[5] == ActiveItemResultRejected)
                        teleporterUses.Remove(ordinal);
                    LogBoth("Active-item request answered profile=" + pending.profile + " item=" + itemId
                        + " ordinal=" + ordinal + " result=" + packet[5] + " reason=" + packet[6]);
                    // The owner confirms the outcome it really holds - after it has dealt with it below.
                    // A terminal unknown has nothing to apply, so "I received the unknown" is the whole
                    // confirmation and goes out here.
                    if (packet[5] == ActiveItemResultExecuted)
                    {
                        if (pending.useBatch != null)
                        {
                            pending.useBatch.Settle(false);
                            if (pending.onExecuted != null && !pending.useBatch.superseded)
                                pending.onExecuted(pending.useBatch.itemRef, packet[27]);
                        }
                        ackPending = true;
                        ackFrom = pending;
                        ackOwnerSlot = mySlot;
                    }
                    else if (packet[5] == ActiveItemResultRejected
                        && packet[6] == ActiveItemReasonIndeterminate)
                    {
                        if (pending.useBatch != null) pending.useBatch.Settle(false);
                        SendActiveItemReceipt(pending, 2);
                    }
                    else if (ordinaryRejection)
                    {
                        if (pending.useBatch != null && pending.useBatch.Settle(true))
                            RollbackRejectedActiveItem(pending.useBatch);
                        SendActiveItemReceipt(pending, ActiveItemReceiptRejected);
                    }
                }
                // A first answer can also arrive after its pending was already abandoned; it is still
                // applied below and confirmed here from the packet itself.
                if (!ackPending && packet[25] == (byte)mySlot && HasManualPeer
                    && ActiveItemAckLookup(mySlot, ordinal) == null
                    && terminal)
                {
                    PendingActiveItemRequest late = new PendingActiveItemRequest();
                    late.itemId = itemId;
                    late.ordinal = ordinal;
                    late.profile = profile;
                    if (profile == ActiveProfileGoopLine) late.lineAimLow = packet[27];
                    late.point = new Vector2(BitConverter.ToSingle(packet, 16),
                        BitConverter.ToSingle(packet, 20));
                    late.flags = (byte)(packet[ActiveItemRequestFlagsOffset]
                        & ~ActiveItemRequestFlagsReceipt);
                    if (packet[5] == ActiveItemResultExecuted)
                    {
                        ackPending = true;
                        ackFrom = late;
                        ackOwnerSlot = mySlot;
                    }
                    else
                    {
                        SendActiveItemReceipt(late, ordinaryRejection ? ActiveItemReceiptRejected : (byte)2);
                    }
                }
                // A shared result this process has to apply is confirmed as well: the authority keeps the
                // record until every consumer that still exists has confirmed, so a consumer whose first
                // delivery was refused is recovered instead of the record being released too early.
                if (packet[25] != (byte)mySlot && (packet[25] > 0 || profile == ActiveProfileHeal) && HasManualPeer
                    && packet[5] == ActiveItemResultExecuted && ActiveProfileHasSharedHalf(profile)
                    && ActiveItemAckLookup(packet[25], ordinal) == null)
                {
                    PendingActiveItemRequest shared = new PendingActiveItemRequest();
                    shared.itemId = itemId;
                    shared.ordinal = ordinal;
                    shared.profile = profile;
                    shared.point = new Vector2(BitConverter.ToSingle(packet, 16),
                        BitConverter.ToSingle(packet, 20));
                    shared.flags = (byte)(packet[ActiveItemRequestFlagsOffset]
                        & ~ActiveItemRequestFlagsReceipt);
                    ackPending = true;
                    ackFrom = shared;
                    ackOwnerSlot = packet[25];
                }
            }
            if (packet[5] != ActiveItemResultExecuted) return;
            int initiatorSlot = packet[25];
            activeEffectsState.activeUseLedger.RecordAcceptance("profile=" + profile + " item=" + itemId + " ordinal=" + ordinal
                + " slot=" + initiatorSlot + " point=(" + x + ", " + y + ")");
            if (profile == ActiveProfileDrill) goto applied;
            // Profile 6 on a receiving peer: the item's own "every player" rule for *this* process's own
            // body.  The initiator's body was healed natively in its own process (and marked there), the
            // host's body in the accept path, so this covers each remaining body exactly once.
            if (profile == ActiveProfileHeal)
            {
                if (!ApplyHealOnThisProcess(item as HealPlayerItem, initiatorSlot, ordinal))
                {
                    // The item is not resolvable here, or this process's own body is not ready: the result
                    // is *not* confirmed, so the authority's re-send brings it back once it can land.
                    activeEffectsState.activeItemPresentationFailed++;
                    LogBoth("Active-item heal result ordinal=" + ordinal + " item=" + itemId
                        + " cannot be applied on this process yet; it stays unconfirmed");
                    return;
                }
                goto applied;
            }
            // Profile 7: only the initiator moves (the item's own rule moves its user), and only to the
            // room the authority picked - the point fields carry that room's own base position.
            if (profile == ActiveProfileEscape)
            {
                if (!ApplyEscapeOnThisProcess(teleporter, new Vector2(x, y), initiatorSlot, ordinal, packet[27]))
                {
                    activeEffectsState.activeItemPresentationFailed++;
                    LogBoth("Active-item escape result ordinal=" + ordinal
                        + " cannot be applied on this process yet; it stays unconfirmed");
                    return;
                }
                goto applied;
            }
            // Profile 8: nothing to construct here on purpose.  The entity is an ordinary world actor in
            // the authority's world, so it arrives - and disappears - through the same host->client
            // actor replication every enemy already uses; a peer that built its own copy would be the
            // divergence this profile exists to remove (measured on the predecessor as a
            // `PortableTurret(Clone)` whose controller was disabled by the client-side enemy freeze).
            if (profile == ActiveProfileSummon)
            {
                activeEffectsState.activeItemSummonAnnounced++;
                goto applied;
            }
            // Profile 9: nothing to construct here either, and for the same reason - the object is a room
            // object in the authority's world and arrives through the environment contract's own spawn
            // state (the same path a host-created folding table already uses), which is what makes it
            // flippable and breakable on every end instead of a local copy with no identity.
            if (profile == ActiveProfileRoomObject)
            {
                activeEffectsState.activeItemRoomObjectAnnounced++;
                goto applied;
            }
            // Profile 10: only the initiator moves, and only to the room the authority resolved (the
            // point fields carry that room's own base position).
            if (profile == ActiveProfileEscapeRope)
            {
                if (!ApplyEscapeRopeOnThisProcess(new Vector2(x, y), initiatorSlot, ordinal))
                {
                    activeEffectsState.activeItemPresentationFailed++;
                    LogBoth("Active-item rope result of ordinal " + ordinal
                        + " cannot be applied on this process yet; it is left unconfirmed");
                    return;
                }
                goto applied;
            }
            // Goop profiles need no presentation here: the cells are replicated as floor state by the
            // goop channel.  Only the strike profile owns a visual of its own.
            if (profile != ActiveProfileStrike) goto applied;
            TargetedAttackPlayerItem strike = item as TargetedAttackPlayerItem;
            if (strike == null || strike.strikeExplosionData == null)
            {
                // The asset is not resolvable here and never will be: retrying cannot change that, so this
                // is a semantic terminal rejection rather than a silent success.
                activeEffectsState.activeUseLedger.RecordSuppressedStrike();
                LogBoth("Active-item strike presentation unavailable on this process for item=" + itemId
                    + " ordinal=" + ordinal + " (no presentation asset); the strike result is closed here");
                goto applied;
            }
            // Pure presentation: the explosion's own effect object, with no gameplay behind it.  The
            // gameplay ran once, on the host, and its consequences arrive through the ordinary
            // replicated state.
            GameObject effect = strike.strikeExplosionData.effect;
            if (effect == null)
            {
                activeEffectsState.activeUseLedger.RecordSuppressedStrike();
                LogBoth("Active-item strike presentation has no effect object for item=" + itemId
                    + " ordinal=" + ordinal + "; the strike result is closed here");
                goto applied;
            }
            try
            {
                UnityEngine.Object.Instantiate(effect, new Vector3(x, y, 0f), Quaternion.identity);
                activeEffectsState.activeItemPresentationPlayed++;
            }
            catch (Exception error)
            {
                // Creating the effect failed for a reason that may be transient (the scene is not ready):
                // this is an unknown local result, so it is never confirmed as applied.  The authority
                // re-sends and the presentation is retried - and the play counter above is only reached
                // once it really exists, so a retry can never produce two effects.
                activeEffectsState.activeItemPresentationFailed++;
                LogBoth("Active-item presentation for " + itemId + " ordinal=" + ordinal
                    + " failed and the result stays unconfirmed: " + error.Message);
                return;
            }
        applied:
            // Confirm only now: the result has been dealt with locally - applied, or legitimately nothing
            // to do because its world half arrives through replication.  A result this process could not
            // apply is never confirmed, and the authority's own per-frame re-send brings it back.
            if (ackPending && ackFrom != null)
            {
                if (ackOwnerSlot == mySlot && profile == ActiveProfileEscape
                    && (packet[27] & TeleporterDestinationMask) == TeleporterRoom)
                {
                    TeleporterUse use;
                    if (teleporterUses.TryGetValue(ordinal, out use) && !use.ReceiptPending)
                    {
                        use.ReceiptPending = true;
                        StartCoroutine(ConfirmTeleporterMovement(ackFrom, use));
                    }
                    return;
                }
                if (ackOwnerSlot == mySlot) SendActiveItemReceipt(ackFrom, 1);
                else SendActiveItemConsumerReceipt(ackFrom, ackOwnerSlot, 1);
            }
        }

        private void MarkActiveItemRetired(int slot, uint ordinal)
        {
            uint watermark;
            if (!activeEffectsState.activeItemWatermarks.TryGetValue(slot, out watermark))
            {
                activeEffectsState.activeItemWatermarks[slot] = ordinal;
                activeEffectsState.activeItemRetiredBits[slot] = 1UL;
                return;
            }
            ulong retired = activeEffectsState.activeItemRetiredBits[slot];
            if (ordinal > watermark)
            {
                uint advance = ordinal - watermark;
                activeEffectsState.activeItemRetiredBits[slot] = ActiveEffectRetirementRules.Advance(retired, advance);
                activeEffectsState.activeItemWatermarks[slot] = ordinal;
            }
            else
            {
                uint age = watermark - ordinal;
                if (!ActiveEffectRetirementRules.IsOutside(age)) activeEffectsState.activeItemRetiredBits[slot] = ActiveEffectRetirementRules.Mark(retired, age);
            }
        }

        // Bridge only data and operations still private to the host; do not expose its mutable state.
        internal static class PlayerPacketAccess
        {
            internal const byte MsgPlayerState = EtgMultiplayerPlugin.MsgPlayerState;
            internal const byte MsgWeaponDescriptor = EtgMultiplayerPlugin.MsgWeaponDescriptor;
            internal const byte MsgWeaponDescriptorRequest = EtgMultiplayerPlugin.MsgWeaponDescriptorRequest;
            internal const byte MsgRunStats = EtgMultiplayerPlugin.MsgRunStats;
            internal const byte MsgVitalsReport = EtgMultiplayerPlugin.MsgVitalsReport;
            internal const byte MsgVitalsSnapshot = EtgMultiplayerPlugin.MsgVitalsSnapshot;
            internal const byte MsgCoopLife = EtgMultiplayerPlugin.MsgCoopLife;
            internal const byte MsgRescuePulse = EtgMultiplayerPlugin.MsgRescuePulse;
            internal const byte MsgPlayerViewport = EtgMultiplayerPlugin.MsgPlayerViewport;
            internal const byte MsgSpectrePhase = EtgMultiplayerPlugin.MsgSpectrePhase;
            internal const byte MsgPlayerName = EtgMultiplayerPlugin.MsgPlayerName;
            internal const byte MsgSuperhotState = EtgMultiplayerPlugin.MsgSuperhotState;
            internal const byte MsgSuperhotReport = EtgMultiplayerPlugin.MsgSuperhotReport;
            internal const byte MsgHuntProgress = EtgMultiplayerPlugin.MsgHuntProgress;
            internal const byte MsgHuntProgressAck = EtgMultiplayerPlugin.MsgHuntProgressAck;
            internal const byte MsgEnemyKillProgress = EtgMultiplayerPlugin.MsgEnemyKillProgress;
            internal const byte MsgEnemyKillProgressAck = EtgMultiplayerPlugin.MsgEnemyKillProgressAck;
            internal const byte MsgBossFlagProgress = EtgMultiplayerPlugin.MsgBossFlagProgress;
            internal const byte MsgBossFlagProgressAck = EtgMultiplayerPlugin.MsgBossFlagProgressAck;
            internal const int PlayerStatePacketSize = EtgMultiplayerPlugin.PlayerStatePacketSize;
            internal const int WeaponFooterOffset = EtgMultiplayerPlugin.WeaponFooterOffset;
            internal const int CoopLifeRecordSize = EtgMultiplayerPlugin.CoopLifeRecordSize;
            internal const int PacketSize = EtgMultiplayerPlugin.PacketSize;

            internal static bool PoseBatch(byte[] data)
            {
                return ValidatePlayerPoseBatchPacket(data);
            }

            internal static bool PoseBatchSlice(byte[] data, int offset, int length)
            {
                return ValidatePlayerPoseBatchPacket(CompletePacketScratch.Copy(data, offset, length));
            }

            internal static bool Name(byte[] data, int offset, int length)
            {
                return Instance != null && IsCompletePlayerNamePacketSlice(new PacketSlice(data, offset, length));
            }

            internal static bool Viewport(PacketSlice packet)
            {
                return IsCompletePlayerViewportSlice(packet);
            }

            internal static bool HuntProgress(PacketSlice packet)
            {
                return HuntProgressPacketValidSlice(packet);
            }

            internal static bool EnemyKillProgress(PacketSlice packet)
            {
                return EnemyKillProgressPacketValidSlice(packet);
            }

            internal static bool BossFlagProgress(PacketSlice packet)
            {
                return BossFlagProgressPacketValidSlice(packet);
            }
        }

        // Private, immutable inputs to the economy domain; packet definitions stay with their owners.
        internal static class EconomyPacketAccess
        {
            internal const byte MsgCoinSpawn = EtgMultiplayerPlugin.MsgCoinSpawn;
            internal const byte MsgCoinClaim = EtgMultiplayerPlugin.MsgCoinClaim;
            internal const byte MsgCoinGrant = EtgMultiplayerPlugin.MsgCoinGrant;
            internal const byte MsgCoinRemove = EtgMultiplayerPlugin.MsgCoinRemove;
            internal const byte MsgCoinGrantAck = EtgMultiplayerPlugin.MsgCoinGrantAck;
            internal const byte MsgCoinLedger = EtgMultiplayerPlugin.MsgCoinLedger;
            internal const byte MsgCoinAnnounce = EtgMultiplayerPlugin.MsgCoinAnnounce;
            internal const byte MsgCoinAdopt = EtgMultiplayerPlugin.MsgCoinAdopt;
            internal const byte MsgCoinResult = EtgMultiplayerPlugin.MsgCoinResult;
            internal const byte MsgCoinBaseline = EtgMultiplayerPlugin.MsgCoinBaseline;
            internal const byte MsgPickupDrop = EtgMultiplayerPlugin.MsgPickupDrop;
            internal const byte MsgPickupSpawn = EtgMultiplayerPlugin.MsgPickupSpawn;
            internal const byte MsgPickupRemove = EtgMultiplayerPlugin.MsgPickupRemove;
            internal const byte MsgPickupClaim = EtgMultiplayerPlugin.MsgPickupClaim;
            internal const byte MsgPickupAck = EtgMultiplayerPlugin.MsgPickupAck;
            internal const byte MsgPickupDropAck = EtgMultiplayerPlugin.MsgPickupDropAck;
            internal const byte MsgPickupReject = EtgMultiplayerPlugin.MsgPickupReject;
            internal const byte MsgPickupShare = EtgMultiplayerPlugin.MsgPickupShare;
            internal const byte MsgPickupShareResult = EtgMultiplayerPlugin.MsgPickupShareResult;
            internal const byte MsgPickupRetract = EtgMultiplayerPlugin.MsgPickupRetract;
            internal const byte MsgActiveItemUse = EtgMultiplayerPlugin.MsgActiveItemUse;
            internal const byte MsgActiveItemUsed = EtgMultiplayerPlugin.MsgActiveItemUsed;
            internal const byte MsgDamageCredit = EtgMultiplayerPlugin.MsgDamageCredit;
            internal const byte MsgCloverReport = EtgMultiplayerPlugin.MsgCloverReport;
            internal const byte MsgSellPickup = EtgMultiplayerPlugin.MsgSellPickup;
            internal const byte MsgSellControl = EtgMultiplayerPlugin.MsgSellControl;
            internal const byte MsgMagnificenceState = EtgMultiplayerPlugin.MsgMagnificenceState;
            internal const byte MsgMagnificencePickup = EtgMultiplayerPlugin.MsgMagnificencePickup;
            internal const byte MsgNpcTradeRequest = EtgMultiplayerPlugin.MsgNpcTradeRequest;
            internal const byte MsgNpcTradeReply = EtgMultiplayerPlugin.MsgNpcTradeReply;
            internal const byte MsgSpiceState = EtgMultiplayerPlugin.MsgSpiceState;
            internal const byte RewardPassiveHoldingMask = EtgMultiplayerPlugin.RewardPassiveHoldingMask;
            internal const byte SellBeginAck = EtgMultiplayerPlugin.SellBeginAck;
            internal const byte SellPitAck = EtgMultiplayerPlugin.SellPitAck;
            internal const byte SellPitStage = EtgMultiplayerPlugin.SellPitStage;
            internal const byte EnvironmentTriggered = EtgMultiplayerPlugin.EnvironmentTriggered;
            internal const byte EnvironmentSellPit = EtgMultiplayerPlugin.EnvironmentSellPit;
            internal const int CoinSpawnPacketSize = EtgMultiplayerPlugin.CoinSpawnPacketSize;
            internal const int CoinClaimPacketSize = EtgMultiplayerPlugin.CoinClaimPacketSize;
            internal const int CoinGrantPacketSize = EtgMultiplayerPlugin.CoinGrantPacketSize;
            internal const int CoinRemovePacketSize = EtgMultiplayerPlugin.CoinRemovePacketSize;
            internal const int CoinGrantAckPacketSize = EtgMultiplayerPlugin.CoinGrantAckPacketSize;
            internal const int CoinLedgerPacketSize = EtgMultiplayerPlugin.CoinLedgerPacketSize;
            internal const int CoinAnnouncePacketSize = EtgMultiplayerPlugin.CoinAnnouncePacketSize;
            internal const int CoinAdoptPacketSize = EtgMultiplayerPlugin.CoinAdoptPacketSize;
            internal const int CoinResultPacketSize = EtgMultiplayerPlugin.CoinResultPacketSize;
            internal const int PacketSize = EtgMultiplayerPlugin.PacketSize;
            internal const int PickupSpawnLength = EtgMultiplayerPlugin.PickupSpawnLength;
            internal const int MaxPickupStateBytes = EtgMultiplayerPlugin.MaxPickupStateBytes;
            internal const int PickupHeaderSize = EtgMultiplayerPlugin.PickupHeaderSize;
            internal const int PickupStateMinimum = EtgMultiplayerPlugin.PickupStateMinimum;
            internal const int SellPickupTailSize = EtgMultiplayerPlugin.SellPickupTailSize;
            internal const int MagnificenceStateSize = EtgMultiplayerPlugin.MagnificenceStateSize;
            internal const int MagnificencePickupSize = EtgMultiplayerPlugin.MagnificencePickupSize;

            internal static PacketSlice Slice(byte[] data, int offset, int length)
            {
                return PacketInput.Slice(data, offset, length);
            }

            internal static bool Finite(float value)
            {
                return IsFinite(value);
            }
        }

        // Only the actor domain needs this view of private host definitions.
        internal static class ActorPacketAccess
        {
            internal const byte MsgEnemySnap = EtgMultiplayerPlugin.MsgEnemySnap;
            internal const byte MsgEnemyRemove = EtgMultiplayerPlugin.MsgEnemyRemove;
            internal const byte MsgEnemySpawn = EtgMultiplayerPlugin.MsgEnemySpawn;
            internal const byte MsgEnemyRequest = EtgMultiplayerPlugin.MsgEnemyRequest;
            internal const byte MsgEnemyDeath = EtgMultiplayerPlugin.MsgEnemyDeath;
            internal const byte MsgEnemyShardBurst = EtgMultiplayerPlugin.MsgEnemyShardBurst;
            internal const byte MsgBossState = EtgMultiplayerPlugin.MsgBossState;
            internal const byte MsgBossAssembly = EtgMultiplayerPlugin.MsgBossAssembly;
            internal const byte MsgBossAssemblyAck = EtgMultiplayerPlugin.MsgBossAssemblyAck;
            internal const byte MsgEnemyStatus = EtgMultiplayerPlugin.MsgEnemyStatus;
            internal const byte MsgJammedAssign = EtgMultiplayerPlugin.MsgJammedAssign;
            internal const byte MsgJammedState = EtgMultiplayerPlugin.MsgJammedState;
            internal const byte MsgLotJPulse = EtgMultiplayerPlugin.MsgLotJPulse;
            internal const byte MsgLotJState = EtgMultiplayerPlugin.MsgLotJState;
            internal const int BossAssemblyPacketSize = EtgMultiplayerPlugin.BossAssemblyPacketSize;
            internal const int PacketSize = EtgMultiplayerPlugin.PacketSize;

            internal static byte[] Exact(byte[] data, int offset, int length)
            {
                return PacketInput.Exact(data, offset, length);
            }

            internal static PacketSlice Slice(byte[] data, int offset, int length)
            {
                return PacketInput.Slice(data, offset, length);
            }

            internal static bool EnemySpawn(byte[] data, int offset, int length)
            {
                return IsCompleteEnemySpawn(data, offset, length);
            }

            internal static bool BossState(int length, int count, byte revision)
            {
                return IsCompleteBossState(length, count, revision);
            }

            internal static bool ShardBurst(byte[] data, byte revision, int offset, int length)
            {
                return ValidateEnemyShardBurst(data, revision, offset, length);
            }

            internal static bool EnemyStatus(PacketSlice slice)
            {
                return ValidEnemyStatusPacketSlice(slice);
            }
        }

        // Immutable plugin definitions and private validators still owned by their subsystems.
        internal static class CombatPacketAccess
        {
            internal const byte MsgEnemyHit = EtgMultiplayerPlugin.MsgEnemyHit;
            internal const byte MsgEnemyHitAck = EtgMultiplayerPlugin.MsgEnemyHitAck;
            internal const byte MsgProjectileContact = EtgMultiplayerPlugin.MsgProjectileContact;
            internal const byte MsgProjectileContactAck = EtgMultiplayerPlugin.MsgProjectileContactAck;
            internal const byte MsgProjectileSnapshot = EtgMultiplayerPlugin.MsgProjectileSnapshot;
            internal const byte MsgProjectileRemove = EtgMultiplayerPlugin.MsgProjectileRemove;
            internal const byte MsgRocketState = EtgMultiplayerPlugin.MsgRocketState;
            internal const byte MsgRocketEnd = EtgMultiplayerPlugin.MsgRocketEnd;
            internal const byte MsgRocketAck = EtgMultiplayerPlugin.MsgRocketAck;
            internal const byte MsgPlayerShots = EtgMultiplayerPlugin.MsgPlayerShots;
            internal const byte MsgPlayerShotEnds = EtgMultiplayerPlugin.MsgPlayerShotEnds;
            internal const byte MsgPlayerMesh = EtgMultiplayerPlugin.MsgPlayerMesh;
            internal const byte MsgPlayerMeshEnds = EtgMultiplayerPlugin.MsgPlayerMeshEnds;
            internal const byte MsgBlankUsed = EtgMultiplayerPlugin.MsgBlankUsed;
            internal const byte MsgBlankAck = EtgMultiplayerPlugin.MsgBlankAck;
            internal const byte EnemyHitInstantSingle = EtgMultiplayerPlugin.EnemyHitInstantSingle;
            internal const byte EnemyHitBlackHoleNova = EtgMultiplayerPlugin.EnemyHitBlackHoleNova;
            internal const byte EnemyHitNativeBlueGuon = EtgMultiplayerPlugin.EnemyHitNativeBlueGuon;
            internal const byte EnemyHitWolf = EtgMultiplayerPlugin.EnemyHitWolf;
            internal const byte EnemyHitNativePlayerExplosion = EtgMultiplayerPlugin.EnemyHitNativePlayerExplosion;
            internal const byte EnemyHitFreeze = EtgMultiplayerPlugin.EnemyHitFreeze;
            internal const byte EnemyHitDevolver = EtgMultiplayerPlugin.EnemyHitDevolver;
            internal const byte EnemyHitNativePlayerSword = EtgMultiplayerPlugin.EnemyHitNativePlayerSword;
            internal const int PacketSize = EtgMultiplayerPlugin.PacketSize;
            internal const int BlankDatagramSize = EtgMultiplayerPlugin.BlankDatagramSize;
            internal const int BlankCapabilityCountOffset = EtgMultiplayerPlugin.BlankCapabilityCountOffset;
            internal const int BlankCapabilityIdsOffset = EtgMultiplayerPlugin.BlankCapabilityIdsOffset;
            internal const uint Magic = EtgMultiplayerPlugin.Magic;

            internal static bool ProjectileRemove(byte[] data, int offset, int length)
            {
                return IsCompleteProjectileRemoveRange(data, offset, length);
            }

            internal static bool HitBatch(byte[] data)
            {
                return ValidateEnemyHitBatchPacket(data);
            }

            internal static bool HitBatchAck(byte[] data, int offset, int length)
            {
                return ValidateEnemyHitBatchAckRange(data, offset, length);
            }

            internal static bool Rocket(PacketSlice packet)
            {
                return IsCompleteRocketPacketSlice(packet);
            }

            internal static bool PlayerShots(byte[] data, bool ending, int offset, int length)
            {
                return IsCompletePlayerShotPacket(data, ending, offset, length);
            }

            internal static bool PlayerMesh(PacketSlice packet)
            {
                return IsCompletePlayerMeshSlice(packet);
            }

            internal static bool Finite(float value)
            {
                return IsFinite(value);
            }

            internal static bool FreezeHit(byte[] data, int offset, int length)
            {
                return FreezeHitPacketValid(data, offset, length);
            }
        }

        private static class CompletePacketScratch
        {
            [ThreadStatic] private static byte[][] buffers;

            internal static byte[] Copy(byte[] data, int offset, int length)
            {
                if (buffers == null) buffers = new byte[WireProtocol.DatagramBudget + 1][];
                byte[] scratch = buffers[length];
                if (scratch == null) scratch = buffers[length] = new byte[length];
                Buffer.BlockCopy(data, offset, scratch, 0, length);
                return scratch;
            }
        }

        internal static class PacketValidationValues
        {
            internal const uint Magic = EtgMultiplayerPlugin.Magic;
            internal const byte ProtocolRevision = EtgMultiplayerPlugin.ProtocolRevision;
            internal const int BossRecordSize = EtgMultiplayerPlugin.BossRecordSize;
            internal const int RoomRecordSize = EtgMultiplayerPlugin.RoomRecordSize;
            internal const int StatsMaxRecordsPerPacket = EtgMultiplayerPlugin.StatsMaxRecordsPerPacket;
            internal const int StatsRecordSize = EtgMultiplayerPlugin.StatsRecordSize;
            internal const int PacketSize = EtgMultiplayerPlugin.PacketSize;
            internal const int VitalsRecordSize = EtgMultiplayerPlugin.VitalsRecordSize;
            internal const byte MsgSuperhotReport = EtgMultiplayerPlugin.MsgSuperhotReport;

            internal static bool IsFinite(float value)
            {
                return EtgMultiplayerPlugin.IsFinite(value);
            }
        }

        private static bool IsCompletePacket(byte[] data, int offset, int length)
        {
            return PacketValidationDispatcher.IsCompletePacket(data, offset, length);
        }

        private static bool IsCompletePacketCore(byte[] data, int offset, int length, PacketEntry entry)
        {
            return PacketValidationDispatcher.IsCompletePacketCore(data, offset, length, entry);
        }

        private static byte[] CopyPacket(byte[] data, int offset, int length)
        {
            return PacketValidationDispatcher.CopyPacket(data, offset, length);
        }

        private static bool TryReadPacketOpcode(byte[] data, int offset, int length, out byte opcode)
        {
            return PacketValidationDispatcher.TryReadPacketOpcode(data, offset, length, out opcode);
        }

        private static bool TryValidatePacketRange(byte[] data, int offset, int length, out bool valid)
        {
            return PacketValidationDispatcher.TryValidatePacketRange(data, offset, length, out valid);
        }

        private static bool TryValidatePacketShape(byte[] data, int offset, int length, byte opcode, out bool valid)
        {
            return PacketValidationDispatcher.TryValidatePacketShape(data, offset, length, opcode, out valid);
        }

        private static bool TryValidatePacketCore(byte[] data, int offset, int length, byte opcode,
            PacketEntry entry, out bool valid)
        {
            return PacketValidationDispatcher.TryValidatePacketCore(data, offset, length, opcode, entry, out valid);
        }

        private static bool IsCompleteBossState(int length, int count, byte revision)
        {
            return PacketValidationDispatcher.IsCompleteBossState(length, count, revision);
        }

        private static bool IsCompleteRoomStatePacket(int length, byte roomCount, byte revision)
        {
            return PacketValidationDispatcher.IsCompleteRoomStatePacket(length, roomCount, revision);
        }

        internal static bool IsCompleteRunStatsPacket(int length, byte count, byte revision)
        {
            return PacketValidationDispatcher.IsCompleteRunStatsPacket(length, count, revision);
        }

        internal static bool IsCompleteSpectrePhasePacket(int length, byte revision)
        {
            return PacketValidationDispatcher.IsCompleteSpectrePhasePacket(length, revision);
        }

        internal static bool IsCompleteVitals0x34Packet(int length)
        {
            return PacketValidationDispatcher.IsCompleteVitals0x34Packet(length);
        }

        internal static bool IsCompleteVitals0x35Packet(int length, byte count)
        {
            return PacketValidationDispatcher.IsCompleteVitals0x35Packet(length, count);
        }

        internal static bool IsCompleteSuperhotPacket(byte[] data, int offset, int length, byte opcode)
        {
            return PacketValidationDispatcher.IsCompleteSuperhotPacket(data, offset, length, opcode);
        }

        private static bool IsCompleteEnemySpawn(byte[] data, int offset, int length)
        {
            return PacketValidationDispatcher.IsCompleteEnemySpawn(data, offset, length);
        }

        private static bool IsCompleteProjectileRemoveRange(byte[] data, int offset, int length)
        {
            return PacketValidationDispatcher.IsCompleteProjectileRemoveRange(data, offset, length);
        }
    }
}
