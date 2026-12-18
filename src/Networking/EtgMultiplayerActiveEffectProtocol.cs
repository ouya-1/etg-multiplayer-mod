using System;
using System.Collections.Generic;
using UnityEngine;
using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;
using ActiveItemAnswer = EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemAnswer;
using PendingActiveItemRequest = EtgMultiplayer.EtgMultiplayerPlugin.PendingActiveItemRequest;
using PendingActiveUseBatch = EtgMultiplayer.EtgMultiplayerPlugin.PendingActiveUseBatch;
using V = EtgMultiplayer.EtgMultiplayerPlugin.AuthorityValues;
using ValidationValues = EtgMultiplayer.EtgMultiplayerPlugin.PacketValidationValues;
using Limits = EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemProtocolLimits;

namespace EtgMultiplayer
{
    internal sealed class ActiveItemProtocolFlow
    {
        private ActiveItemProtocolFlow() { }

        // Keep the legacy world start at 16..23. Bit 6 marks a 14-bit turn in the six
        // profile-local flag bits and reserved byte 27. Bit 7 remains receipt-only.
        internal static bool EncodeLineAim(Vector2 aim, out byte flags, out byte low)
        {
            flags = low = 0;
            if (!ValidationValues.IsFinite(aim.x) || !ValidationValues.IsFinite(aim.y) || aim.sqrMagnitude < 0.0001f) return false;
            int turn = (int)Math.Round(Math.Atan2(aim.y, aim.x) * (8192.0 / Math.PI)) & 16383;
            flags = (byte)(0x40 | (turn >> 8));
            low = (byte)(turn & 255);
            return true;
        }

        internal static bool ResolveLineAim(byte flags, byte low, Vector2 start, Vector2 origin,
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
            if (flags != 0 || low != 0 || !ValidationValues.IsFinite(length) || length < 0.01f) return false;
            aim = aim / length;
            return true;
        }

        internal static PendingActiveUseBatch Capture(PlayerItem item)
        {
            return new PendingActiveUseBatch {
                itemRef = item, itemId = item.PickupObjectId, preUses = item.numberOfUses,
                preRoomCooldown = item.CurrentRoomCooldown, preTimeCooldown = item.CurrentTimeCooldown,
                preDamageCooldown = item.CurrentDamageCooldown
            };
        }

        internal static PendingActiveUseBatch Begin(PlayerItem item)
        {
            PendingActiveUseBatch batch;
            if (!PendingActiveUseBatch.armed.TryGetValue(item, out batch)) return Capture(item);
            PendingActiveUseBatch.armed.Remove(item);
            return batch;
        }

        // Only a new submission, not a failed CanBeUsed check, supersedes an
        // earlier spend. Parts of the same native use share one rollback decision.
        internal static void Supersede(List<PendingActiveItemRequest> requests, PlayerItem item,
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
        internal static bool Settle(PendingActiveUseBatch batch, bool definitelyRejected)
        {
            if (batch.remainingPending <= 0) return false;
            if (!definitelyRejected) batch.anyExecuted = true;
            batch.remainingPending--;
            if (batch.remainingPending != 0 || batch.anyExecuted || batch.rolledBack || batch.superseded) return false;
            batch.rolledBack = true;
            return true;
        }

        // Retransmission is what makes the suppressed local effect safe: the owner consumed the item
        // natively already, so a request lost silently would be an item spent with nothing in the
        // world.  The host answers duplicates by re-announcing the executed point, never by
        // executing it twice.
        internal static void SendActiveItemRequest(EtgMultiplayerPlugin host, PendingActiveItemRequest pending)
        {
            EtgMultiplayerActiveEffectsState state = host.AuthorityState;
            bool firstSend = pending.attempts == 0 && !pending.deferred;
            bool blocked = host.ProtocolWaitingForRecovery(firstSend, pending.ordinal);
            // Queued releases must stay within 63 of every pending activation, even
            // before its first retry. Remember released requests so a fresh submission
            // just after the queue drains cannot push one out of the window either.
            bool waitingForWindow = false;
            if (!blocked && firstSend && pending.IsActivation)
            {
                foreach (PendingActiveItemRequest earlier in state.activeItemPending)
                {
                    if (ReferenceEquals(earlier, pending)) break;
                    if (!earlier.IsActivation || earlier.ordinal >= pending.ordinal) continue;
                    // Retain the fast-burst grace only for two immediate submissions.
                    bool unresolved = pending.waitingForOrdinal || earlier.releasedFromQueue
                        || earlier.onExecuted != null || earlier.deferred || earlier.overtaken
                        || earlier.attempts >= Limits.ActiveItemMaxAttempts || Time.unscaledTime >= earlier.deadline;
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
                    host.AuthorityLogBoth((waitingForWindow ? "Active-item request waiting for an earlier ordinal: ordinal "
                        : "Active-item request waiting for recovery or a durable ordinal reservation: ordinal ") + pending.ordinal);
                }
                // Recheck only the head on tick. A real outcome may have opened the
                // window immediately; durable reservation polling stays rate limited.
                pending.nextAttemptAt = Time.unscaledTime + (blocked ? V.ActiveItemAnswerResendInterval : 0f);
                return;
            }
            if (pending.waitingForOrdinal)
            {
                pending.waitingForOrdinal = false;
                pending.releasedFromQueue = true;
                pending.deadline = Time.unscaledTime + Limits.ActiveItemGiveUpSeconds;
            }
            pending.attempts++;
            pending.nextAttemptAt = Time.unscaledTime + pending.retryInterval;
            state.activeItemUseSent++;
            if (!host.ProtocolHasHost)
            {
                state.activeUseLedger.RecordInvalidUse();
                state.activeItemPending.Remove(pending);
                host.AuthorityLogBoth("Active-item use profile=" + pending.profile + " item=" + pending.itemId
                    + " dropped: no host connection");
                return;
            }
            byte[] packet = BuildActiveItemRequest(host, pending);
            if (packet == null)
            {
                state.activeUseLedger.RecordInvalidUse();
                state.activeItemPending.Remove(pending);
                host.AuthorityLogBoth("Active-item request dropped: no wire ID for local item " + pending.itemId);
                return;
            }
            if (pending.profile == V.ActiveProfileGoopLine) packet[27] = pending.lineAimLow;
            state.activeUseLedger.RecordRequest(packet);
            host.ProtocolSendToHost(packet);
            if (pending.attempts == 1)
                host.AuthorityLogBoth("Active-item request sent profile=" + pending.profile + " item=" + pending.itemId
                    + " ordinal=" + pending.ordinal + " point=" + pending.point);
        }

        // Diagnostic hook for the fixture: the submission whose loss would spend a client's item
        // without anything happening in the world is retransmitted on purpose, so the host's
        // exactly-once answer can be measured instead of assumed.  profile 0 means "the newest
        // request of any profile".
        internal static void ResendLastActiveItemRequestForTest(EtgMultiplayerPlugin host, int copies)
        {
            ResendActiveItemRequestForTest(host, copies, 0);
        }

        internal static void ResendActiveItemRequestForTest(EtgMultiplayerPlugin host, int copies, byte profile)
        {
            EtgMultiplayerActiveEffectsState state = host.AuthorityState;
            if (!host.AuthorityIsClient || !host.ProtocolHasHost) return;
            byte[] request = null;
            if (profile == 0)
            {
                for (int i = state.lastActiveItemRequestByProfile.Length - 1; i >= 0; i--)
                    if (state.lastActiveItemRequestByProfile[i] != null) { request = state.lastActiveItemRequestByProfile[i]; break; }
            }
            else if (profile < state.lastActiveItemRequestByProfile.Length)
                request = state.lastActiveItemRequestByProfile[profile];
            if (request == null) return;
            for (int i = 0; i < copies; i++) host.ProtocolSendToHost(request);
            host.AuthorityLogBoth("Active-item request profile=" + profile + " retransmitted " + copies
                + " times for the exactly-once test");
        }

        internal static int ActiveItemWireId(EtgMultiplayerPlugin host, int localId)
        {
            return host.ProtocolItems != null ? host.ProtocolItems.ToWirePickupId(localId) : -1;
        }

        internal static PlayerItem ReadActiveItem(EtgMultiplayerPlugin host, int wireId)
        {
            int localId = host.ProtocolItems != null ? host.ProtocolItems.FromWirePickupId(wireId) : -1;
            if (localId < 0) return null;
            try { return PickupObjectDatabase.GetById(localId) as PlayerItem; }
            catch (Exception) { return null; }
        }

        internal static byte[] BuildActiveItemRequest(EtgMultiplayerPlugin host, PendingActiveItemRequest pending)
        {
            EtgMultiplayerActiveEffectsState state = host.AuthorityState;
            int wireId = ActiveItemWireId(host, pending.itemId);
            if (wireId < 0) return null;
            byte[] packet = new byte[V.ActiveItemUseDatagramSize];
            EtgMultiplayerPlugin.PutActiveItemFields(packet, wireId, pending.ordinal, pending.point);
            packet[4] = V.MsgActiveItemUse;
            packet[5] = host.ProtocolSlot;
            packet[6] = 0;
            packet[7] = V.ProtocolRevision;
            packet[V.ActiveItemProfileOffset] = pending.profile;
            packet[V.ActiveItemRequestFlagsOffset] = pending.flags;
            if (pending.profile < state.lastActiveItemRequestByProfile.Length)
                state.lastActiveItemRequestByProfile[pending.profile] = packet;
            return packet;
        }

        // The receipt the initiator sends back for an accepted result.  It reuses the request opcode and
        // the accepted ordinal together with the receipt flag: an authority that does not know the flag
        // sees an ordinal at or below its watermark and only re-sends the recorded answer, so a receipt
        // can never be executed as a second activation.  `packet[6]` says what is being confirmed: 1 the
        // shared result was applied here, 2 a terminal unknown was received, 3 a definite rejection
        // was received. Nothing is ever confirmed before it happened.
        internal static void SendActiveItemReceipt(EtgMultiplayerPlugin host, PendingActiveItemRequest pending, byte kind)
        {
            EtgMultiplayerActiveEffectsState state = host.AuthorityState;
            if (!host.AuthorityIsClient || !host.ProtocolHasHost) return;
            byte[] packet = BuildActiveItemRequest(host, pending);
            if (packet == null) return;
            packet[V.ActiveItemRequestFlagsOffset] = (byte)(pending.flags | V.ActiveItemRequestFlagsReceipt);
            packet[6] = kind;
            if (pending.profile == V.ActiveProfileGoopLine) packet[27] = pending.lineAimLow;
            // Byte 25 names the result's owner.  A request never used it, so an authority that does not
            // know the receipt flag reads exactly the request it always read.
            packet[25] = (byte)host.ProtocolSlot;
            state.activeUseLedger.RecordRequest(packet);
            if (!RememberActiveItemAck(host, host.ProtocolSlot, pending.ordinal, packet)) return;
            host.ProtocolSendToHost(packet);
            state.activeItemAnswerConfirmationsSent++;
        }

        // A process that has to apply the shared half of somebody else's result confirms that result too:
        // the authority keeps the record until every consumer that still exists has confirmed, so a
        // refused first delivery is recovered instead of the record being released too early.
        internal static void SendActiveItemConsumerReceipt(EtgMultiplayerPlugin host, PendingActiveItemRequest shared, int ownerSlot, byte kind)
        {
            EtgMultiplayerActiveEffectsState state = host.AuthorityState;
            if (!host.AuthorityIsClient || !host.ProtocolHasHost) return;
            byte[] packet = BuildActiveItemRequest(host, shared);
            if (packet == null) return;
            packet[V.ActiveItemRequestFlagsOffset] = (byte)(shared.flags | V.ActiveItemRequestFlagsReceipt);
            packet[6] = kind;
            packet[25] = (byte)ownerSlot;
            state.activeUseLedger.RecordRequest(packet);
            if (!RememberActiveItemAck(host, ownerSlot, shared.ordinal, packet)) return;
            host.ProtocolSendToHost(packet);
            state.activeItemAnswerConfirmationsSent++;
        }

        // The receipts this process sent, keyed by the result's owner slot and ordinal: an answer that
        // arrives again is confirmed from these bytes (for its owner) instead of being applied twice.
        internal static byte[] ActiveItemAckLookup(EtgMultiplayerPlugin host, int ownerSlot, uint ordinal)
        {
            EtgMultiplayerActiveEffectsState state = host.AuthorityState;
            Dictionary<uint, byte[]> table;
            if (!state.activeItemAckPackets.TryGetValue(ownerSlot, out table)) return null;
            byte[] packet;
            return table.TryGetValue(ordinal, out packet) ? packet : null;
        }

        // The first receipt for an ordinal is the one repeated forever (the same bytes), and the ring is
        // bounded per owner: a replay of a result that old cannot be produced by the authority either,
        // because its own record of that ordinal is gone.
        internal static bool RememberActiveItemAck(EtgMultiplayerPlugin host, int ownerSlot, uint ordinal, byte[] packet)
        {
            EtgMultiplayerActiveEffectsState state = host.AuthorityState;
            Dictionary<uint, byte[]> table;
            if (!state.activeItemAckPackets.TryGetValue(ownerSlot, out table))
            {
                table = new Dictionary<uint, byte[]>();
                state.activeItemAckPackets[ownerSlot] = table;
            }
            if (table.ContainsKey(ordinal)) return false;
            table[ordinal] = packet;
            Queue<uint> order;
            if (!state.activeItemAckOrder.TryGetValue(ownerSlot, out order))
            {
                order = new Queue<uint>();
                state.activeItemAckOrder[ownerSlot] = order;
            }
            order.Enqueue(ordinal);
            while (order.Count > Limits.ActiveItemAckCapacityPerSlot)
            {
                uint oldest = order.Dequeue();
                table.Remove(oldest);
                state.activeItemAckReclaims++;
            }
            return true;
        }

        internal static void TickActiveItemRequests(EtgMultiplayerPlugin host, float dt)
        {
            EtgMultiplayerActiveEffectsState state = host.AuthorityState;
            // Only the host tick drives scheduled recovery; admission pressure cannot refill its quota.
            if (!host.AuthorityIsClient)
            {
                state.activeUseLedger.EndBatch();
                if (state.activeItemPending.Count > 0) state.activeItemPending.Clear();
                if (state.activeItemLate.Count > 0) state.activeItemLate.Clear();
                host.ProtocolClearEscapes();
                if (host.AuthorityHosting)
                {
                    ActiveItemAuthorityFlow.ResendUnconfirmedActiveItemAnswers(host, Time.unscaledTime);
                    // A consumer whose slot provably changed hands has retired its requirement; the record
                    // is re-evaluated here so it can be reclaimed without waiting for another receipt.
                    foreach (Dictionary<uint, ActiveItemAnswer> table in state.activeItemAnswers.Values)
                    {
                        foreach (KeyValuePair<uint, ActiveItemAnswer> pair in table)
                        {
                            if (pair.Value.confirmed || !ActiveItemAuthorityFlow.IsActiveItemAnswerSettled(host, pair.Value)) continue;
                            pair.Value.confirmed = true;
                            state.activeItemAnswerConfirmed++;
                            host.AuthorityLogBoth("Active-item result settled with no consumer left to confirm it: ordinal "
                                + pair.Key);
                        }
                    }
                }
                return;
            }
            if (state.activeItemPending.Count == 0) return;
            float now = Time.unscaledTime;
            PendingActiveItemRequest firstWaiter = null;
            for (int i = 0; i < state.activeItemPending.Count; i++)
            {
                PendingActiveItemRequest pending = state.activeItemPending[i];
                if (pending.waitingForOrdinal)
                {
                    if (firstWaiter == null) firstWaiter = pending;
                    continue;
                }
                if (pending.retireUnprovenAt > 0f && now >= pending.retireUnprovenAt)
                {
                    // Silence ends retransmission, not settlement. Do not spend space
                    // on purely additive effects that can use the ordinary late path.
                    state.activeItemPending.RemoveAt(i--);
                    if (pending.useBatch == state.activeItemUseInFlightBatch) state.activeUseLedger.EndBatch();
                    if (pending.profile == V.ActiveProfileEscape)
                    {
                        host.ProtocolDetachEscape(pending);
                    }
                    if (pending.useBatch != null || pending.lateEscape != null || pending.profile == V.ActiveProfileGoopLine)
                    {
                        if (state.activeItemLate.Count == PendingActiveItemRequest.LateCapacity)
                        {
                            // An evicted part is unknown: its siblings cannot prove a refund.
                            PendingActiveUseBatch oldest = state.activeItemLate[0].useBatch;
                            if (oldest != null) oldest.Settle(false);
                            state.activeItemLate.RemoveAt(0);
                        }
                        state.activeItemLate.Add(pending);
                    }
                    state.activeItemUseAbandoned++;
                    continue;
                }
                if (!pending.deferred
                    && (now >= pending.deadline || pending.attempts >= Limits.ActiveItemMaxAttempts))
                {
                    // No age-only expiry: capacity backpressure or silence alone must
                    // never drop an activation still admissible inside the host window.
                    pending.deferred = true;
                    pending.attempts = 0;
                    pending.retryInterval = V.ActiveItemAnswerResendInterval;
                    pending.nextAttemptAt = now + pending.retryInterval;
                    pending.deadline = now + Limits.ActiveItemGiveUpSeconds;
                    state.activeItemUseUnresolved++;
                    host.AuthorityLogBoth("Active-item request is unresolved after the fast retry budget profile="
                        + pending.profile + " item=" + pending.itemId + " ordinal=" + pending.ordinal
                        + " (kept pending; the native consumption already happened)");
                    continue;
                }
            }
            // Walk from the last stopping point, not always the newest eight entries. Preserve
            // one place for durable-ordinal waiters, whose first sends must stay in order.
            int budget = Limits.ActiveItemRetryQuota;
            for (int left = state.activeItemPending.Count; left > 0 && budget > 0 && state.activeItemPending.Count > 0; left--)
            {
                // Keep the existing reverse retry order, resuming where this tick's quota ran out.
                int retryIndex = state.activeUseLedger.NextRetryIndex(state.activeItemPending.Count);
                PendingActiveItemRequest pending = state.activeItemPending[retryIndex];
                if (!pending.waitingForOrdinal && now >= pending.nextAttemptAt)
                {
                    if (budget == 1 && firstWaiter != null)
                    {
                        // Offer the final slot to the FIFO head. A closed window or a
                        // durable poll sends nothing, so this due retry keeps the slot.
                        if (now >= firstWaiter.nextAttemptAt) SendActiveItemRequest(host, firstWaiter);
                        if (!firstWaiter.waitingForOrdinal)
                        {
                            state.activeUseLedger.DeferRetry(); // resume with the displaced retry
                            return;
                        }
                        firstWaiter = null;
                    }
                    SendActiveItemRequest(host, pending);
                    budget--;
                }
            }
            if (firstWaiter == null) return;
            for (int index = 0; index < state.activeItemPending.Count && budget > 0;)
            {
                PendingActiveItemRequest pending = state.activeItemPending[index];
                if (pending.waitingForOrdinal)
                {
                    if (now < pending.nextAttemptAt) break;
                    SendActiveItemRequest(host, pending);
                    budget--;
                    if (pending.waitingForOrdinal) break;
                }
                if (index < state.activeItemPending.Count && ReferenceEquals(state.activeItemPending[index], pending)) index++;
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
        internal static void HandleActiveItemAnswerConfirmation(EtgMultiplayerPlugin host, Peer connection, byte[] packet, int itemId,
            uint ordinal, Vector2 point, byte profile, byte requestFlags)
        {
            EtgMultiplayerActiveEffectsState state = host.AuthorityState;
            int ownerSlot = packet[25];
            Peer owner;
            Guid incarnation;
            if (ownerSlot == 0 && profile == V.ActiveProfileHeal)
                incarnation = host.ProtocolLocalIncarnation();
            else if (ActiveItemAuthorityFlow.TryPeerBySlot(host, ownerSlot, out owner))
                incarnation = owner.incarnationId;
            else
            {
                state.activeItemAckRejected++;
                return;
            }
            // A delayed receipt is a lookup, never an admission or a slot rebind.
            Guid boundOwner;
            Dictionary<uint, ActiveItemAnswer> table;
            ActiveItemAnswer entry;
            if (!state.activeItemAnswerIncarnation.TryGetValue(ownerSlot, out boundOwner) || boundOwner != incarnation
                || !state.activeItemAnswers.TryGetValue(incarnation, out table)
                || !table.TryGetValue(ordinal, out entry) || entry.ownerSlot != ownerSlot
                || entry.generation != state.activeItemAnswerGeneration)
            {
                state.activeItemAckRejected++;
                if (host.AuthorityVerboseLogs) host.AuthorityLogBoth("Active-item receipt rejected: ordinal " + ordinal
                    + " is not a recorded result of slot " + ownerSlot);
                return;
            }
            // A receipt echoes the fields it really saw: the initiator repeats its own request (the
            // request point), a consumer only ever saw the answer (the applied point).  Both name this
            // activation; anything else is a claim about a different one.
            bool namesTheRequestPoint = entry.requestPoint.x == point.x && entry.requestPoint.y == point.y;
            bool namesTheAppliedPoint = entry.appliedPoint.x == point.x && entry.appliedPoint.y == point.y;
            if (entry.itemId != itemId || entry.profile != profile
                || (profile == V.ActiveProfileGoopLine && entry.packet[27] != packet[27])
                || (!namesTheRequestPoint && !namesTheAppliedPoint)
                || (entry.flags & ~V.ActiveItemRequestFlagsReceipt)
                    != (requestFlags & ~V.ActiveItemRequestFlagsReceipt))
            {
                state.activeItemAckRejected++;
                host.AuthorityLogBoth("Active-item receipt rejected: it does not describe the recorded activation, ordinal "
                    + ordinal + " slot " + ownerSlot);
                return;
            }
            if (!entry.consumers.Contains(connection.assignedSlot))
            {
                state.activeItemAckRejected++;
                host.AuthorityLogBoth("Active-item receipt rejected: slot " + connection.assignedSlot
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
                state.activeItemAckRejected++;
                host.AuthorityLogBoth("Active-item receipt rejected: slot " + connection.assignedSlot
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
                    state.activeItemAckRejected++;
                    return;
                }
                if (entry.unknownAcked) return;
                entry.unknownAcked = true;
            }
            else if (kind == Limits.ActiveItemReceiptRejected)
            {
                // Only the owner can acknowledge a definite rejection; no effect is claimed.
                if (entry.unknown || entry.result != V.ActiveItemResultRejected
                    || entry.reason < V.ActiveItemReasonUnknownItem || entry.reason > V.ActiveItemReasonProfile
                    || connection.assignedSlot != ownerSlot)
                {
                    state.activeItemAckRejected++;
                    return;
                }
                entry.ownerAcked = true;
                if (!entry.acked.Add(connection.assignedSlot)) return;
            }
            else if (kind == 1)
            {
                if (entry.unknown || entry.result != V.ActiveItemResultExecuted)
                {
                    state.activeItemAckRejected++;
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
                state.activeItemAckRejected++;
                host.AuthorityLogBoth("Active-item receipt rejected: unknown kind " + kind + " for ordinal " + ordinal);
                return;
            }
            entry.nextResendAt = Time.unscaledTime + V.ActiveItemAnswerResendInterval;
            state.activeItemAnswerAcknowledgements++;
            host.AuthorityLogBoth("Active-item result confirmed by slot " + connection.assignedSlot + " (kind=" + kind
                + "): ordinal " + ordinal + " owner=" + ownerSlot);
            if (!entry.confirmed && ActiveItemAuthorityFlow.IsActiveItemAnswerSettled(host, entry))
            {
                entry.confirmed = true;
                state.activeItemAnswerConfirmed++;
                host.AuthorityLogBoth("Active-item result settled and reclaimable: ordinal " + ordinal
                    + " slot " + ownerSlot);
            }
        }

        internal static void SendActiveItemUsed(EtgMultiplayerPlugin host, Peer recipient, int itemId, uint ordinal, byte profile, Vector2 point,
            byte result, byte reason)
        {
            byte[] packet = BuildActiveItemUsedPacket(host, recipient.assignedSlot, itemId, ordinal, profile,
                point, result, reason);
            if (packet == null) return;
            foreach (KeyValuePair<PeerHandle, Peer> pair in host.AuthorityPeers)
            {
                if (!ReferenceEquals(pair.Value, recipient)) continue;
                host.AuthorityTrySendWorldPacketToPeer(packet, pair.Key);
                return;
            }
        }

        // One activation answer as bytes.  Recorded answers are replayed from these very bytes, so a
        // retransmission cannot differ from the answer that was already sent.
        internal static byte[] BuildActiveItemUsedPacket(EtgMultiplayerPlugin host, int slot, int itemId, uint ordinal, byte profile, Vector2 point,
            byte result, byte reason)
        {
            int wireId = ActiveItemWireId(host, itemId);
            if (wireId < 0) return null;
            byte[] packet = new byte[V.ActiveItemUseDatagramSize];
            EtgMultiplayerPlugin.PutActiveItemFields(packet, wireId, ordinal, point);
            packet[4] = EtgMultiplayerPlugin.EconomyPacketAccess.MsgActiveItemUsed;
            packet[5] = result;
            packet[6] = reason;
            packet[7] = V.ProtocolRevision;
            // A shared result names the activation's owner in the first
            // reserved byte: a receiver has to key its own once-per-activation application by
            // (initiator, ordinal) and two peers can both start their own ordinals at one.
            packet[25] = (byte)slot;
            packet[V.ActiveItemProfileOffset] = profile;
            return packet;
        }

        // ---- receiver side ----

        internal static void HandleActiveItemUsed(EtgMultiplayerPlugin host, byte[] packet)
        {
            EtgMultiplayerActiveEffectsState state = host.AuthorityState;
            if (!host.AuthoritySessionStarted || !host.AuthorityIsClient || packet == null || packet.Length != V.ActiveItemUseDatagramSize) return;
            // Do not settle a pending use (or run a special result) on an invalid answer.
            float x = BitConverter.ToSingle(packet, 16), y = BitConverter.ToSingle(packet, 20);
            if (packet[4] != EtgMultiplayerPlugin.EconomyPacketAccess.MsgActiveItemUsed || packet[7] != V.ProtocolRevision
                || packet[25] > V.MaxPeers || (packet[25] == 0 && packet[V.ActiveItemProfileOffset] != V.ActiveProfileHeal)
                || BitConverter.ToUInt32(packet, 12) == 0 || !ValidationValues.IsFinite(x) || !ValidationValues.IsFinite(y)
                || (packet[5] == V.ActiveItemResultExecuted ? packet[6] != V.ActiveItemReasonNone
                    : packet[5] != V.ActiveItemResultRejected || packet[6] < V.ActiveItemReasonUnknownItem
                        || packet[6] > V.ActiveItemReasonIndeterminate))
            {
                state.activeUseLedger.RecordInvalidUse();
                return;
            }
            int wireId = BitConverter.ToInt32(packet, 8);
            PlayerItem item = ReadActiveItem(host, wireId);
            if (item == null) { state.activeUseLedger.RecordInvalidUse(); return; }
            int itemId = item.PickupObjectId;
            uint ordinal = BitConverter.ToUInt32(packet, 12);
            byte profile = packet[V.ActiveItemProfileOffset];
            bool oldOwnResult = host.AuthorityIsClient && host.ProtocolSlot != 0 && packet[25] == host.ProtocolSlot && ordinal <= state.activeItemRestoredOrdinal;
            if (host.ProtocolHandledEnd(packet, itemId, ordinal, profile)) return;
            TeleporterPrototypeItem teleporter = item as TeleporterPrototypeItem;
            if (profile == V.ActiveProfileEscape && teleporter == null && packet[5] == V.ActiveItemResultExecuted) return;
            if (profile == V.ActiveProfileEscape && packet[27] == Limits.TeleporterFlash)
            {
                if (oldOwnResult || !host.AuthorityIsClient || packet[25] != host.ProtocolSlot || packet[5] != V.ActiveItemResultExecuted) return;
                host.ProtocolApplyFlash(ordinal);
                return;
            }
            bool ordinaryRejection = packet[5] == V.ActiveItemResultRejected
                && packet[6] >= V.ActiveItemReasonUnknownItem && packet[6] <= V.ActiveItemReasonProfile;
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
            if (host.AuthorityIsClient)
            {
                // A result this process already received, applied and confirmed - only its receipt was
                // lost.  It is confirmed again from the recorded bytes and nothing is applied twice;
                // this is what lets an authority release a record whose confirmation never arrived.  The
                // recorded receipt is only repeated when the replayed packet really describes it: a
                // reused ordinal carrying another activation is never confirmed from an old receipt.
                if (packet[25] > 0 || profile == V.ActiveProfileHeal)
                {
                    byte[] replayedReceipt = ActiveItemAckLookup(host, packet[25], ordinal);
                    if (replayedReceipt != null)
                    {
                        byte expectedKind = packet[5] == V.ActiveItemResultExecuted ? (byte)1
                            : ordinaryRejection ? Limits.ActiveItemReceiptRejected
                            : packet[5] == V.ActiveItemResultRejected && packet[6] == V.ActiveItemReasonIndeterminate
                                ? (byte)2 : (byte)0;
                        bool namesThisResult = BitConverter.ToInt32(replayedReceipt, 8) == wireId
                            && replayedReceipt[V.ActiveItemProfileOffset] == profile
                            && replayedReceipt[6] == expectedKind
                            && (replayedReceipt[V.ActiveItemRequestFlagsOffset] & ~V.ActiveItemRequestFlagsReceipt)
                                == packet[V.ActiveItemRequestFlagsOffset]
                            && (profile != V.ActiveProfileGoopLine || replayedReceipt[27] == packet[27])
                            && replayedReceipt[25] == packet[25];
                        if (namesThisResult)
                        {
                            if (host.ProtocolHasHost)
                            {
                                host.ProtocolSendToHost(replayedReceipt);
                                state.activeItemAnswerReacks++;
                                if (host.AuthorityVerboseLogs) host.AuthorityLogBoth("Active-item result of ordinal " + ordinal
                                    + " was already confirmed; the receipt is sent again");
                            }
                            return;
                        }
                        // A conflicting replay is not a new activation. In particular, it
                        // must not fall through to a second shared effect or presentation.
                        state.activeUseLedger.RecordInvalidUse();
                        return;
                    }
                }
                if (oldOwnResult) return;
                // A lost drill receipt can be replayed after the room has closed.
                // Only the first application still needs proof of local entry.
                if (profile == V.ActiveProfileDrill && packet[5] == V.ActiveItemResultExecuted)
                {
                    if (!host.ProtocolDrillEntered(new Vector2(x, y))) return;
                }
                bool terminal = ordinaryRejection || packet[5] == V.ActiveItemResultExecuted
                    || (packet[5] == V.ActiveItemResultRejected && packet[6] == V.ActiveItemReasonIndeterminate);
                int liveCount = packet[25] != (byte)host.ProtocolSlot ? 0 : state.activeItemPending.Count;
                int lateCount = packet[25] != (byte)host.ProtocolSlot ? 0 : state.activeItemLate.Count;
                bool matchedNewer = false;
                // Retired snapshots share the terminal path, but never restart a retry
                // or advance the retirement window a second time.
                for (int i = liveCount + lateCount - 1; i >= 0; i--)
                {
                    bool retired = i >= liveCount;
                    PendingActiveItemRequest pending = retired ? state.activeItemLate[i - liveCount] : state.activeItemPending[i];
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
                            pending.retireUnprovenAt = Time.unscaledTime + Limits.ActiveItemGiveUpSeconds;
                    }
                    if (pending.ordinal != ordinal) continue;
                    // A mismatched answer must not fall through to a synthetic late
                    // receipt. Deferred carries no aim; every terminal line result does.
                    if (pending.itemId != itemId || pending.profile != profile) return;
                    if (terminal && (packet[V.ActiveItemRequestFlagsOffset] != pending.flags
                        || (profile == V.ActiveProfileGoopLine && packet[27] != pending.lineAimLow)))
                        return;
                    if (!terminal && (retired || packet[5] != V.ActiveItemResultRejected
                        || packet[6] != V.ActiveItemReasonDeferred)) return;
                    matchedNewer = !retired;
                    // The result contract: `Deferred` is not an outcome - the authority has not admitted
                    // the activation yet - so the pending stays and keeps retrying (the authority answers
                    // again once the record has room).  `Indeterminate` is terminal: the authority cannot
                    // stand behind what happened, so nothing is applied, nothing is refunded and the
                    // request is never replayed.
                    if (packet[5] == V.ActiveItemResultRejected && packet[6] == V.ActiveItemReasonDeferred)
                    {
                        // A repeated deferral of the same attempt neither restores the fast
                        // budget nor postpones that retry forever. Stagger consecutive ordinals.
                        pending.deferred = true;
                        if (pending.lastDeferredAttempt != pending.attempts)
                        {
                            pending.lastDeferredAttempt = pending.attempts;
                            float slow = V.ActiveItemAnswerResendInterval + (pending.ordinal & 7u) * 0.0625f;
                            pending.retryInterval = Math.Max(pending.retryInterval, slow);
                            pending.nextAttemptAt = Math.Max(pending.nextAttemptAt,
                                Time.unscaledTime + pending.retryInterval);
                        }
                        state.activeItemUseDeferredAnswers++;
                        host.AuthorityLogBoth("Active-item request deferred by the authority (kept pending) profile="
                            + pending.profile + " item=" + itemId + " ordinal=" + ordinal);
                        continue;
                    }
                    if (packet[5] == V.ActiveItemResultRejected && packet[6] == V.ActiveItemReasonIndeterminate)
                    {
                        state.activeItemUseIndeterminateAnswers++;
                        host.AuthorityLogBoth("Active-item request answered indeterminate profile=" + pending.profile
                            + " item=" + itemId + " ordinal=" + ordinal
                            + " (no application, no refund, no replay)");
                    }
                    if (retired)
                    {
                        state.activeItemLate.RemoveAt(i - liveCount);
                        if (packet[5] == V.ActiveItemResultExecuted && pending.lateEscape != null
                            && (pending.useBatch == null || !pending.useBatch.superseded))
                            host.ProtocolRestoreEscape(ordinal, pending.lateEscape);
                    }
                    else state.activeItemPending.RemoveAt(i);
                    if (profile == V.ActiveProfileEscape && packet[5] == V.ActiveItemResultRejected)
                        host.ProtocolForgetEscape(ordinal);
                    host.AuthorityLogBoth("Active-item request answered profile=" + pending.profile + " item=" + itemId
                        + " ordinal=" + ordinal + " result=" + packet[5] + " reason=" + packet[6]);
                    // The owner confirms the outcome it really holds - after it has dealt with it below.
                    // A terminal unknown has nothing to apply, so "I received the unknown" is the whole
                    // confirmation and goes out here.
                    if (packet[5] == V.ActiveItemResultExecuted)
                    {
                        if (pending.useBatch != null)
                        {
                            pending.useBatch.Settle(false);
                            if (pending.onExecuted != null && !pending.useBatch.superseded)
                                pending.onExecuted(pending.useBatch.itemRef, packet[27]);
                        }
                        ackPending = true;
                        ackFrom = pending;
                        ackOwnerSlot = host.ProtocolSlot;
                    }
                    else if (packet[5] == V.ActiveItemResultRejected
                        && packet[6] == V.ActiveItemReasonIndeterminate)
                    {
                        if (pending.useBatch != null) pending.useBatch.Settle(false);
                        SendActiveItemReceipt(host, pending, 2);
                    }
                    else if (ordinaryRejection)
                    {
                        if (pending.useBatch != null && pending.useBatch.Settle(true))
                            host.ProtocolRollback(pending.useBatch);
                        SendActiveItemReceipt(host, pending, Limits.ActiveItemReceiptRejected);
                    }
                }
                // A first answer can also arrive after its pending was already abandoned; it is still
                // applied below and confirmed here from the packet itself.
                if (!ackPending && packet[25] == (byte)host.ProtocolSlot && host.ProtocolHasHost
                    && ActiveItemAckLookup(host, host.ProtocolSlot, ordinal) == null
                    && terminal)
                {
                    PendingActiveItemRequest late = new PendingActiveItemRequest();
                    late.itemId = itemId;
                    late.ordinal = ordinal;
                    late.profile = profile;
                    if (profile == V.ActiveProfileGoopLine) late.lineAimLow = packet[27];
                    late.point = new Vector2(BitConverter.ToSingle(packet, 16),
                        BitConverter.ToSingle(packet, 20));
                    late.flags = (byte)(packet[V.ActiveItemRequestFlagsOffset]
                        & ~V.ActiveItemRequestFlagsReceipt);
                    if (packet[5] == V.ActiveItemResultExecuted)
                    {
                        ackPending = true;
                        ackFrom = late;
                        ackOwnerSlot = host.ProtocolSlot;
                    }
                    else
                    {
                        SendActiveItemReceipt(host, late, ordinaryRejection ? Limits.ActiveItemReceiptRejected : (byte)2);
                    }
                }
                // A shared result this process has to apply is confirmed as well: the authority keeps the
                // record until every consumer that still exists has confirmed, so a consumer whose first
                // delivery was refused is recovered instead of the record being released too early.
                if (packet[25] != (byte)host.ProtocolSlot && (packet[25] > 0 || profile == V.ActiveProfileHeal) && host.ProtocolHasHost
                    && packet[5] == V.ActiveItemResultExecuted && ActiveItemAuthorityFlow.ActiveProfileHasSharedHalf(profile)
                    && ActiveItemAckLookup(host, packet[25], ordinal) == null)
                {
                    PendingActiveItemRequest shared = new PendingActiveItemRequest();
                    shared.itemId = itemId;
                    shared.ordinal = ordinal;
                    shared.profile = profile;
                    shared.point = new Vector2(BitConverter.ToSingle(packet, 16),
                        BitConverter.ToSingle(packet, 20));
                    shared.flags = (byte)(packet[V.ActiveItemRequestFlagsOffset]
                        & ~V.ActiveItemRequestFlagsReceipt);
                    ackPending = true;
                    ackFrom = shared;
                    ackOwnerSlot = packet[25];
                }
            }
            if (packet[5] != V.ActiveItemResultExecuted) return;
            int initiatorSlot = packet[25];
            state.activeUseLedger.RecordAcceptance("profile=" + profile + " item=" + itemId + " ordinal=" + ordinal
                + " slot=" + initiatorSlot + " point=(" + x + ", " + y + ")");
            if (profile == V.ActiveProfileDrill) goto applied;
            // Profile 6 on a receiving peer: the item's own "every player" rule for *this* process's own
            // body.  The initiator's body was healed natively in its own process (and marked there), the
            // host's body in the accept path, so this covers each remaining body exactly once.
            if (profile == V.ActiveProfileHeal)
            {
                if (!host.ProtocolApplyHeal(item as HealPlayerItem, initiatorSlot, ordinal))
                {
                    // The item is not resolvable here, or this process's own body is not ready: the result
                    // is *not* confirmed, so the authority's re-send brings it back once it can land.
                    state.activeItemPresentationFailed++;
                    host.AuthorityLogBoth("Active-item heal result ordinal=" + ordinal + " item=" + itemId
                        + " cannot be applied on this process yet; it stays unconfirmed");
                    return;
                }
                goto applied;
            }
            // Profile 7: only the initiator moves (the item's own rule moves its user), and only to the
            // room the authority picked - the point fields carry that room's own base position.
            if (profile == V.ActiveProfileEscape)
            {
                if (!host.ProtocolApplyEscape(teleporter, new Vector2(x, y), initiatorSlot, ordinal, packet[27]))
                {
                    state.activeItemPresentationFailed++;
                    host.AuthorityLogBoth("Active-item escape result ordinal=" + ordinal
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
            if (profile == V.ActiveProfileSummon)
            {
                state.activeItemSummonAnnounced++;
                goto applied;
            }
            // Profile 9: nothing to construct here either, and for the same reason - the object is a room
            // object in the authority's world and arrives through the environment contract's own spawn
            // state (the same path a host-created folding table already uses), which is what makes it
            // flippable and breakable on every end instead of a local copy with no identity.
            if (profile == V.ActiveProfileRoomObject)
            {
                state.activeItemRoomObjectAnnounced++;
                goto applied;
            }
            // Profile 10: only the initiator moves, and only to the room the authority resolved (the
            // point fields carry that room's own base position).
            if (profile == V.ActiveProfileEscapeRope)
            {
                if (!host.ProtocolApplyRope(new Vector2(x, y), initiatorSlot, ordinal))
                {
                    state.activeItemPresentationFailed++;
                    host.AuthorityLogBoth("Active-item rope result of ordinal " + ordinal
                        + " cannot be applied on this process yet; it is left unconfirmed");
                    return;
                }
                goto applied;
            }
            // Goop profiles need no presentation here: the cells are replicated as floor state by the
            // goop channel.  Only the strike profile owns a visual of its own.
            if (profile != V.ActiveProfileStrike) goto applied;
            TargetedAttackPlayerItem strike = item as TargetedAttackPlayerItem;
            if (strike == null || strike.strikeExplosionData == null)
            {
                // The asset is not resolvable here and never will be: retrying cannot change that, so this
                // is a semantic terminal rejection rather than a silent success.
                state.activeUseLedger.RecordSuppressedStrike();
                host.AuthorityLogBoth("Active-item strike presentation unavailable on this process for item=" + itemId
                    + " ordinal=" + ordinal + " (no presentation asset); the strike result is closed here");
                goto applied;
            }
            // Pure presentation: the explosion's own effect object, with no gameplay behind it.  The
            // gameplay ran once, on the host, and its consequences arrive through the ordinary
            // replicated state.
            GameObject effect = strike.strikeExplosionData.effect;
            if (effect == null)
            {
                state.activeUseLedger.RecordSuppressedStrike();
                host.AuthorityLogBoth("Active-item strike presentation has no effect object for item=" + itemId
                    + " ordinal=" + ordinal + "; the strike result is closed here");
                goto applied;
            }
            try
            {
                UnityEngine.Object.Instantiate(effect, new Vector3(x, y, 0f), Quaternion.identity);
                state.activeItemPresentationPlayed++;
            }
            catch (Exception error)
            {
                // Creating the effect failed for a reason that may be transient (the scene is not ready):
                // this is an unknown local result, so it is never confirmed as applied.  The authority
                // re-sends and the presentation is retried - and the play counter above is only reached
                // once it really exists, so a retry can never produce two effects.
                state.activeItemPresentationFailed++;
                host.AuthorityLogBoth("Active-item presentation for " + itemId + " ordinal=" + ordinal
                    + " failed and the result stays unconfirmed: " + error.Message);
                return;
            }
        applied:
            // Confirm only now: the result has been dealt with locally - applied, or legitimately nothing
            // to do because its world half arrives through replication.  A result this process could not
            // apply is never confirmed, and the authority's own per-frame re-send brings it back.
            if (ackPending && ackFrom != null)
            {
                if (ackOwnerSlot == host.ProtocolSlot && profile == V.ActiveProfileEscape
                    && (packet[27] & V.TeleporterDestinationMask) == V.TeleporterRoom)
                {
                    host.ProtocolConfirmMovement(ackFrom, ordinal);
                    return;
                }
                if (ackOwnerSlot == host.ProtocolSlot) SendActiveItemReceipt(host, ackFrom, 1);
                else SendActiveItemConsumerReceipt(host, ackFrom, ackOwnerSlot, 1);
            }
        }

        internal static void MarkActiveItemRetired(EtgMultiplayerPlugin host, int slot, uint ordinal)
        {
            EtgMultiplayerActiveEffectsState state = host.AuthorityState;
            uint watermark;
            if (!state.activeItemWatermarks.TryGetValue(slot, out watermark))
            {
                state.activeItemWatermarks[slot] = ordinal;
                state.activeItemRetiredBits[slot] = 1UL;
                return;
            }
            ulong retired = state.activeItemRetiredBits[slot];
            if (ordinal > watermark)
            {
                uint advance = ordinal - watermark;
                state.activeItemRetiredBits[slot] = ActiveEffectRetirementRules.Advance(retired, advance);
                state.activeItemWatermarks[slot] = ordinal;
            }
            else
            {
                uint age = watermark - ordinal;
                if (!ActiveEffectRetirementRules.IsOutside(age)) state.activeItemRetiredBits[slot] = ActiveEffectRetirementRules.Mark(retired, age);
            }
        }
    }
}
