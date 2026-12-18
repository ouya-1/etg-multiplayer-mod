using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class CoinBaselineDelivery
        {
            internal Peer peer;
            internal Guid incarnation, wire;
            internal uint epoch;
            internal CoinBaselineWire.Snapshot snapshot;
            internal int cursor;
            internal float nextAt;
        }

        private readonly CoinBaselineSnapshotStateCore coinBaselineSnapshots = new CoinBaselineSnapshotStateCore();
        private readonly Dictionary<int, CoinBaselineDelivery> coinBaselineDeliveries =
            new Dictionary<int, CoinBaselineDelivery>();
        private CoinBaselineWire.Receiver coinBaselineReceiver = new CoinBaselineWire.Receiver();
        private bool coinSnapshotApplying;
        private uint coinSnapshotRevisionBoundary;

        // A stack-only adapter over this plugin. No snapshot or delivery state lives in the pump.
        internal struct CoinBaselinePort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal CoinBaselinePort(EtgMultiplayerPlugin owner) { this.owner = owner; }

            internal bool PrepareHost()
            {
                owner.TryRolloverHostCoins();
                return owner.currencyState.pendingCoinExpirations.Count == 0 && owner.hosting && owner.sessionStarted;
            }
            internal int HostFloor { get { return owner.hostFloorCounter; } }
            internal const byte GroundedPhase = CoinPhaseGrounded;
            internal bool AtSequenceLimit { get { return owner.coinBaselineSnapshots.AtSequenceLimit; } }
            internal ulong PreparedSequence { get { return owner.coinBaselineSnapshots.PreparedSequence; } }
            internal ulong CommitSequence() { return owner.coinBaselineSnapshots.CommitNextSequence(); }
            internal byte[] BuildPayload() { return owner.BuildCoinBaseline(); }
            internal Peer PeerAt(int slot) { return owner.FindPeerBySlot(slot); }

            internal void ClearDeliveries() { owner.coinBaselineDeliveries.Clear(); }
            internal void RemoveDelivery(int slot) { owner.coinBaselineDeliveries.Remove(slot); }
            internal void Enqueue(int slot, Peer peer, CoinBaselineWire.Snapshot snapshot)
            {
                owner.coinBaselineDeliveries[slot] = new CoinBaselineDelivery {
                    peer = peer, incarnation = peer.incarnationId, wire = owner.wireSessionId,
                    epoch = owner.sessionEpoch, snapshot = snapshot
                };
            }

            // Keep the selected delivery across the send, just as the original loop did.
            // Neither the dictionary nor the private delivery is exposed.
            internal struct Seat
            {
                private readonly CoinBaselineDelivery delivery;
                internal Seat(EtgMultiplayerPlugin owner, int slot)
                {
                    owner.coinBaselineDeliveries.TryGetValue(slot, out delivery);
                }
                internal bool Exists { get { return delivery != null; } }
                internal bool Matches(CoinBaselinePort port, Peer current)
                {
                    return delivery != null && current != null && delivery.peer == current
                        && delivery.incarnation == current.incarnationId && delivery.epoch == port.owner.sessionEpoch
                        && delivery.wire == port.owner.wireSessionId && delivery.snapshot.floor == port.owner.hostFloorCounter;
                }
                internal float NextAt { get { return delivery.nextAt; } }
                internal byte[] Packet(float retryAt)
                {
                    delivery.nextAt = retryAt;
                    return delivery.snapshot.Packet(delivery.cursor);
                }
                internal bool Advance() { return ++delivery.cursor == delivery.snapshot.Count; }
            }

            internal Seat DeliveryAt(int slot) { return new Seat(owner, slot); }
            internal SendResult Send(byte[] packet, Peer peer)
            { return owner.TrySendTo(owner.WrapRunPacket(packet), peer.handle); }

            internal bool ClientStarted { get { return owner.IsClient && owner.sessionStarted; } }
            internal bool HasLocalSeat { get { return owner.mySlot > 0; } }
            internal int LocalFloor { get { return owner.myFloor; } }
            internal CoinBaselineWire.Result Accept(byte[] packet, out byte[] payload)
            { return owner.coinBaselineReceiver.Accept(packet, owner.wireSessionId, owner.sessionEpoch, owner.myFloor, out payload); }
            internal bool HasCurrentWindow()
            {
                owner.coinBaselineSnapshots.ExpireStale(owner);
                return owner.coinBaselineSnapshots.HasPending;
            }
            internal bool HasPayload { get { return owner.coinBaselineSnapshots.HasPayload; } }
            internal bool RetryDue(float now) { return owner.coinBaselineSnapshots.RetryDue(now); }
            internal void BeginOrKeep(ulong sequence) { owner.BeginOrKeepCoinBaselineSnapshot(sequence); }
            internal bool MarkNewChunk(byte[] packet) { return owner.coinBaselineSnapshots.MarkNewChunk(packet); }
            internal const float RequestSeconds = CoinBaselineRequestSeconds;
            internal void DeferRetry(float nextRetry)
            {
                owner.coinBaselineSnapshots.DeferPendingRetry(nextRetry);
                owner.currencyState.coinIncomeProgress.DeferBaselineRequest(nextRetry);
            }
            internal void Complete(byte[] payload) { owner.coinBaselineSnapshots.CompletePending(payload); }
            internal void Release() { owner.coinBaselineSnapshots.ReleasePending(); }
            internal void CancelInstallIfAllowed()
            {
                if (owner.recoveryReadiness.GameplayAllowed) owner.recoveryReadiness.CancelInstall("coin-snapshot-pending");
            }
            internal void Request(string reason) { owner.RequestIncomeBaseline(reason); }
            internal void ApplyIfReady()
            {
                if (owner.IncomeApplicationReady(true)) owner.coinBaselineSnapshots.ApplyPending(owner);
            }
        }

        private bool TryAdvanceHostCoinCut()
        { return CoinBaselineTransferPump.TryAdvanceHostCoinCut(new CoinBaselinePort(this), currencyState); }
        private void QueueCoinBaseline(Peer peer)
        { CoinBaselineTransferPump.QueueCoinBaseline(new CoinBaselinePort(this), currencyState, peer); }
        private void TickCoinBaselineTransfers(float now)
        { CoinBaselineTransferPump.TickCoinBaselineTransfers(new CoinBaselinePort(this), now); }
        private void TickCoinBaselineRecovery(float now)
        { CoinBaselineTransferPump.TickCoinBaselineRecovery(new CoinBaselinePort(this), currencyState, now); }
        private void HandleCoinBaselineChunk(byte[] packet)
        { CoinBaselineTransferPump.HandleCoinBaselineChunk(new CoinBaselinePort(this), currencyState, packet); }

        internal bool MatchesCoinBaselineSnapshot(CoinBaselineWire.Receiver receiver, Guid wire, uint epoch,
            uint binding, int floor, Guid branch)
        {
            return receiver == coinBaselineReceiver && wire == wireSessionId && epoch == sessionEpoch
                && binding == localOriginBinding && floor == myFloor && branch == IncomeBranch();
        }

        private void BeginOrKeepCoinBaselineSnapshot(ulong sequence)
        {
            if (!coinBaselineSnapshots.IsCurrentSequence(this, sequence))
                coinBaselineSnapshots.Begin(coinBaselineReceiver, wireSessionId, sessionEpoch, myFloor,
                    localOriginBinding, IncomeBranch(), sequence);
        }

        internal void ApplyPendingCoinSnapshot(byte[] payload)
        {
            // Recheck namespace, branch, watermark and terminal evidence at
            // install time; the transfer frontier is not a coin generation.
            coinSnapshotApplying = true;
            coinSnapshotRevisionBoundary = coinBaselineReceiver.Frontier;
            try { HandleCoinBaseline(payload); }
            finally { coinSnapshotApplying = false; }
        }

        private void ResetCoinBaselineTransfers()
        {
            coinBaselineDeliveries.Clear();
            coinBaselineReceiver = new CoinBaselineWire.Receiver();
            coinBaselineSnapshots.ResetSequence();
            coinSnapshotApplying = false;
            coinSnapshotRevisionBoundary = 0;
        }

        private const byte MsgNpcTradeRequest = 0xB3;
        private const byte MsgNpcTradeReply = 0xB4;
        private readonly NpcTradeInbox npcTradeInbox = new NpcTradeInbox();
        private sealed class NpcTradeNativeNotReadyException : Exception
        {
            public NpcTradeNativeNotReadyException() : base("NPC native service or pose is not yet ready.") { }
        }

        private sealed class NpcTradeOutbound
        {
            public PeerHandle destination;
            public Guid operation, payment;
            public byte type;
            public NpcTradeCommand command;
            public List<byte[]> packets;
            public int index, bytes;
        }
        private readonly List<NpcTradeOutbound> npcTradeOutgoing = new List<NpcTradeOutbound>();
        private readonly Dictionary<string, float> npcTradeNextSend = new Dictionary<string, float>();
        private Func<byte[], bool, byte[]> npcTradeEquipmentProjection;
        private Func<byte[], bool, byte[]> NpcTradeEquipmentProjection
        {
            get { return npcTradeEquipmentProjection ?? (npcTradeEquipmentProjection = MapNpcTradeEquipment); }
        }

        private byte[] MapNpcTradeEquipment(byte[] bytes, bool toWire)
        {
            byte[] result = TryMapNpcTradeEquipment(bytes, toWire);
            NpcTradeCodec.Require(result != null, "unknown gun in equipment receipt");
            return result;
        }

        private byte[] TryMapNpcTradeEquipment(byte[] bytes, bool toWire)
        {
            // Grow on distinct, validated receipts: the evil muncher can query many more
            // payments than the ordinary two-gun recipe. No per-peer buffer is reserved.
            CompatPickupWireMap map = pickupWireMap;
            byte[] cached = npcTradeJournal.Lookup(map, bytes, toWire);
            if (cached != null) return cached;

            RecoveryEquipment equipment = DecodeNpcTradeEquipment(bytes);
            PickupState state = equipment.state;
            int id = toWire ? ToWireGunId(state.pickupId) : FromWireGunId(state.pickupId);
            if (id == NoRemoteGun) return null;
            bool changed = id != state.pickupId;
            state.pickupId = id;
            // Decode verified that both merged lists have the same length and order.
            for (int i = 0; i < equipment.mergedGuns.Count; i++)
            {
                int merged = equipment.mergedGuns[i];
                id = toWire ? ToWireGunId(merged) : FromWireGunId(merged);
                if (id == NoRemoteGun) return null;
                changed |= id != merged;
                state.mergedGunIds[i] = equipment.mergedGuns[i] = id;
            }
            // Keep private snapshots: neither the caller's journal nor the receive buffer
            // (which takes the local IDs after projection) is an immutable cache key.
            byte[] source = (byte[])bytes.Clone();
            byte[] projected = changed ? EncodeNpcTradeEquipment(equipment) : source;
            npcTradeJournal.Remember(map, source, projected, toWire);
            return changed ? projected : bytes;
        }

        private bool QueueNpcTradeMessage(NpcTrade trade, NpcTradeCommand command, Guid payment, PeerHandle destination, byte type)
        {
            int buffered = 0;
            foreach (NpcTradeOutbound pending in npcTradeOutgoing)
            {
                buffered += pending.bytes;
                if (pending.destination.Equals(destination) && pending.type == type && pending.operation == trade.id
                    && pending.command == command && pending.payment == payment) return false;
            }
            if (npcTradeOutgoing.Count >= 64) return false;
            byte[] payload = NpcTradeWire.Payload(trade, payment, NpcTradeEquipmentProjection);
            if (buffered + payload.Length > 2 * NpcTradeCodec.MaxBytes) return false;
            npcTradeOutgoing.Add(new NpcTradeOutbound { destination = destination, type = type, operation = trade.id,
                payment = payment, command = command, packets = NpcTradeWire.Encode(type, command, payload), bytes = payload.Length });
            return true;
        }

        private bool QueueNpcTradeRequest(NpcTrade trade, NpcTradeCommand command, Guid payment)
        {
            if (!IsClient) return false;
            string key = trade.id.ToString("N") + ":" + (byte)command + ":" + payment.ToString("N");
            float next;
            if (npcTradeNextSend.TryGetValue(key, out next) && Time.unscaledTime < next) return false;
            if (!QueueNpcTradeMessage(trade, command, payment, manualPeer, MsgNpcTradeRequest)) return false;
            npcTradeNextSend[key] = Time.unscaledTime + 1f;
            return true;
        }

        private void TickNpcTradeNetwork()
        {
            int budget = 4;
            while (budget-- > 0 && npcTradeOutgoing.Count > 0)
            {
                NpcTradeOutbound next = npcTradeOutgoing[0];
                // Every fragment is in the existing authenticated run envelope and the
                // reliable BULK lane. It never bypasses transport policy or packet budgets.
                SendRunPacket(next.packets[next.index], next.destination);
                if (++next.index == next.packets.Count) npcTradeOutgoing.RemoveAt(0);
            }
        }

        private bool NpcRemoteInReach(int slot, Vector2 target, float maximum, out Peer remote)
        {
            remote = null;
            if (slot == 0)
            {
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                return CanUseLocalNpc(player) && ((Vector2)player.CenterPosition - target).sqrMagnitude <= maximum * maximum;
            }
            PlayerVitals vitals;
            if (!remotePlayers.TryGetValue(slot, out remote) || !remote.hasPos || remote.floor != hostFloorCounter
                || Time.unscaledTime < remote.lastPacketTime || Time.unscaledTime - remote.lastPacketTime > 1.5f
                || !playerVitals.TryGetValue(slot, out vitals) || (vitals.flags & 1) != 0) return false;
            return ((Vector2)remote.netPos + vitals.hitboxOffset - target).sqrMagnitude <= maximum * maximum;
        }

        private bool ValidateNpcReservationNative(NpcTrade request, NpcTradePayment ticket, int slot)
        {
            Component service = ResolveNpcService(request);
            if (service == null) return false;
            TalkDoerLite talk = service.GetComponent<TalkDoerLite>();
            if (talk == null && service is WitchCauldronController)
            {
                TalkDoerLite[] candidates = service.GetComponentsInChildren<TalkDoerLite>();
                if (candidates.Length == 1)
                {
                    talk = candidates[0];
                }
                else
                {
                    for (int i = 0; i < candidates.Length && talk == null; i++)
                    {
                        TalkDoerLite candidate = candidates[i];
                        if (candidate == null) continue;
                        PlayMakerFSM fsm = candidate.GetComponent<PlayMakerFSM>();
                        if (fsm == null || fsm.FsmStates == null) continue;
                        for (int s = 0; s < fsm.FsmStates.Length && talk == null; s++)
                        {
                            HutongGames.PlayMaker.FsmStateAction[] actions = fsm.FsmStates[s].Actions;
                            if (actions == null) continue;
                            for (int a = 0; a < actions.Length; a++)
                                if (actions[a] is HutongGames.PlayMaker.Actions.TossCurrentGunInPot) { talk = candidate; break; }
                        }
                    }
                }
            }
            if (talk == null) return false;
            RecoveryEquipment equipment = DecodeNpcTradeEquipment(ticket.equipment);
            Peer remote;
            float radius = talk.GetOverrideMaxDistance();
            if (radius < 0f) radius = 3f;
            if (!IsFinite(radius) || radius <= 0f || !NpcRemoteInReach(slot, service.transform.position, float.MaxValue, out remote)) return false;
            // Peer poses advertise transform position; native interaction uses the
            // hitbox center on both ends. NpcRemoteInReach already checked this vitals entry.
            Vector2 point = slot == 0 ? GameManager.Instance.PrimaryPlayer.CenterPosition
                : (Vector2)remote.netPos + playerVitals[slot].hitboxOffset;
            // Do not run GetDistanceToPoint's BestActivePlayer/IsInteractable test for a
            // remote participant (or for the local payer already INSIDE the conversation).
            // Those are host-local flags. The native interaction geometry is shared.
            if (!IsFinite(point.x) || !IsFinite(point.y) || !talk.gameObject.activeSelf
                || !(NpcServiceDistance(talk, point) <= radius)) return false;
            if (slot != 0) return remote.remoteGunId == equipment.state.pickupId;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            return ReferenceEquals(talk.TalkingPlayer, player) && ticket.inventoryIndex < player.inventory.AllGuns.Count
                && ReferenceEquals(player.inventory.AllGuns[ticket.inventoryIndex], player.CurrentGun)
                && NpcTradeCodec.Same(ticket.equipment, EncodeNpcTradeEquipment(CaptureRecoveryEquipment(player.CurrentGun)));
        }

        private static float NpcServiceDistance(TalkDoerLite talk, Vector2 point)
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

        private static bool SameNpcRequestPayments(NpcTrade current, NpcTrade request, bool allowOneNew)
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

        private NpcTrade ProcessNpcTradeCommand(NpcTrade request, NpcTradeCommand command, Guid payment,
            Guid participant, int slot)
        {
            if (!EnsureNpcHostTransactions() || participant == Guid.Empty || request.host != participantId
                || request.participant != participant || request.branch != CurrentBranchId()
                || request.epoch != sessionEpoch || request.floor > hostFloorCounter) return null;
            NpcTradeCodec.Validate(new List<NpcTrade> { request });
            NpcTrade current = npcTradeJournal.Find(request.id);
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
            if (npcTradeHostInventoryMismatch) return null;
            int expectedGeneration = npcTradeGeneration;
            List<NpcTrade> next = npcTradeJournal.Snapshot();
            NpcTrade target = NpcTradeCodec.Find(next, request.id);
            if (command == NpcTradeCommand.Reserve)
            {
                NpcTradePayment ticket = request.Payment(payment);
                if (ticket == null || ticket.stage != NpcTradePaymentStage.Reserved
                    || ticket.local != NpcTradeLocalPayment.Waiting || request.floor != hostFloorCounter
                    || request.result != null || request.proposedResult != null || request.claim != NpcTradeClaim.None) return null;
                if (target != null && target.Payment(payment) != null) return NpcTradeCodec.Copy(current);
                if (target != null && !NpcTradeCodec.CanAppendPayment(target)) return null;
                foreach (NpcTrade other in npcTradeJournal)
                    if (other.id != request.id && other.service == request.service && other.floor == request.floor
                        && other.branch == request.branch && NpcTradeCodec.HoldsService(other)
                        && (other.participant == request.participant
                            || (request.kind != 2 && !other.reusable && other.result != null))) return null;
                // Bulk authority and realtime pose packets are separate lanes. A stale pose
                // is not a permanent refusal and must not strand a legitimate request nonce.
                if (!ValidateNpcReservationNative(request, ticket, slot)) throw new NpcTradeNativeNotReadyException();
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
                        if (request.payments.Count != 1 || !HarmlessUnreservedNpcTrade(request)) return null;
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
                    if (request.proposedResult == null || request.floor != hostFloorCounter || ResolveNpcService(request) == null) return null;
                    RecoveryEquipment result = DecodeNpcTradeEquipment(request.proposedResult);
                    if (!(PickupObjectDatabase.GetById(result.state.pickupId) is Gun)
                        || (new Vector2(request.rewardX - request.x, request.rewardY - request.y)).sqrMagnitude > 144f) return null;
                    int id = target.pickupId > 0 ? target.pickupId : nextPickupNetId;
                    if (id <= 0 || id == int.MaxValue) return null;
                    NpcTradeCodec.CommitResult(target, id, request.proposedResult, request.rewardX, request.rewardY);
                }
                else if (command == NpcTradeCommand.Claim)
                {
                    if (target.result == null || request.pickupId != target.pickupId
                        || !NpcTradeCodec.Same(request.result, target.result)) return null;
                    if (target.claim == NpcTradeClaim.None)
                    {
                        Peer remote;
                        if (target.floor != hostFloorCounter || !NpcRemoteInReach(slot,
                            new Vector2(target.rewardX, target.rewardY), 3f, out remote)) return null;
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
            if (expectedGeneration != npcTradeGeneration || !CommitNpcHostTransactions(next)) return null;
            pickupGrantAndIdentity.ObserveTradePickup(target.pickupId);
            return NpcTradeCodec.Copy(npcTradeJournal.Find(target.id));
        }

        private void HandleNpcTradeRequest(byte[] packet, PeerHandle source)
        {
            QueueRecoveryReceive(packet, source);
        }

        private void ProcessReceivedNpcTradeRequest(byte[] packet, PeerHandle source)
        {
            Peer connection;
            if (!hosting || IsClient || !sessionStarted || !peers.TryGetValue(source, out connection)
                || connection.assignedSlot <= 0 || connection.participantId == Guid.Empty
                || currentEnvelopeBinding == 0 || currentEnvelopeBinding != connection.originBinding
                || connection.recoveryRequired || !recoveryReadiness.GameplayAllowed) return;
            NpcTrade request = null;
            Guid payment = Guid.Empty;
            NpcTradeCommand command = 0;
            try
            {
                byte[] payload = npcTradeInbox.Accept(connection.participantId, currentEnvelopeBinding, packet,
                    Time.unscaledTime, out command);
                if (payload == null) return;
                request = NpcTradeWire.ReadPayload(payload, out payment, NpcTradeEquipmentProjection);
                NpcTrade reply = ProcessNpcTradeCommand(request, command, payment, connection.participantId, connection.assignedSlot);
                // A denial never says that an unknown native debit was refunded.
                QueueNpcTradeMessage(reply ?? request, reply == null ? NpcTradeCommand.Rejected : command,
                    payment, source, MsgNpcTradeReply);
            }
            catch (Exception error)
            {
                bool deferred = error is NpcTradeNativeNotReadyException;
                if (!deferred) ReportNpcInteractionError(error);
                // Malformed undecodable data has no trustworthy reply identity. Well-formed
                // commands which fail a state/capacity precondition get an explicit response.
                if (request != null)
                {
                    bool capacity = error is System.IO.InvalidDataException
                        && (error.Message == "NPC trade: journal capacity" || error.Message == "NPC trade: payment capacity"
                            || error.Message == "NPC trade: trade capacity");
                    QueueNpcTradeMessage(request, deferred ? NpcTradeCommand.Deferred
                        : capacity ? NpcTradeCommand.CapacityRefused : NpcTradeCommand.Rejected,
                        payment, source, MsgNpcTradeReply);
                }
            }
        }

        private void HandleNpcTradeReply(byte[] packet)
        {
            QueueRecoveryReceive(packet, manualPeer);
        }

        private void ProcessReceivedNpcTradeReply(byte[] packet)
        {
            if (!IsClient || !sessionStarted) return;
            try
            {
                NpcTradeCommand command;
                Guid host = ParticipantForSlot(0);
                byte[] payload = npcTradeInbox.Accept(host, currentEnvelopeBinding, packet, Time.unscaledTime, out command);
                if (payload == null) return;
                Guid payment; NpcTrade reply = NpcTradeWire.ReadPayload(payload, out payment, NpcTradeEquipmentProjection);
                if (reply.host != host || reply.participant != participantId || reply.branch != NpcAuthorityBranch()
                    || reply.epoch != sessionEpoch || reply.floor > myFloor) return;
                int expectedGeneration = npcTradeGeneration;
                NpcTrade local = npcTradeJournal.Find(reply.id);
                if (local == null || !NpcTradeCodec.SameIdentity(local, reply)
                    || (payment != Guid.Empty && (local.Payment(payment) == null
                        || (reply.Payment(payment) == null && (command != NpcTradeCommand.Query || local.Payment(payment).authorized))))) return;
                // No grant/cancel decision was committed. Keep the same waiting nonce and
                // action; its original context/deadline still controls the eventual resume.
                if (command == NpcTradeCommand.Deferred) return;
                if (command == NpcTradeCommand.Rejected || command == NpcTradeCommand.CapacityRefused)
                {
                    foreach (NpcTradeAction pending in npcTradeActions.Values)
                        if (pending.operation == reply.id && pending.payment == payment && !pending.nativeDebitEntered)
                            CancelNpcTradeAction(pending);
                    NpcTradePayment refused = local.Payment(payment);
                    if (command == NpcTradeCommand.CapacityRefused && refused != null && !refused.authorized
                        && refused.local == NpcTradeLocalPayment.Cancelled)
                    {
                        // Capacity is monotone within this branch (no journal eviction). The
                        // host cannot accept a delayed reserve for this unentered nonce later.
                        refused.stage = NpcTradePaymentStage.Cancelled; npcTradeJournal.RecordChange();
                        if (npcTradeNextSend.Count > 0 && local.result == null && local.proposedResult == null)
                        {
                            bool cancelled = true;
                            foreach (NpcTradePayment item in local.payments)
                                if (item.stage != NpcTradePaymentStage.Cancelled) { cancelled = false; break; }
                            if (cancelled)
                            {
                                string prefix = reply.id.ToString("N") + ":";
                                List<string> stale = null;
                                foreach (string key in npcTradeNextSend.Keys)
                                    if (key.StartsWith(prefix, StringComparison.Ordinal))
                                        (stale ?? (stale = new List<string>())).Add(key);
                                if (stale != null) foreach (string key in stale) npcTradeNextSend.Remove(key);
                            }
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
                MergeNpcTradeLocalEvidence(merged, local);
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
                    List<NpcTrade> next = npcTradeJournal.Snapshot();
                    next.RemoveAll(delegate(NpcTrade value) { return value.id == merged.id; }); next.Add(merged);
                    if (!npcTradeJournal.TryPublish(expectedGeneration, next)) return;
                }
                foreach (NpcTradeAction pending in npcTradeActions.Values)
                    if (pending.operation == reply.id && pending.payment == payment && !pending.nativeStarted
                        && !pending.rejected && (command == NpcTradeCommand.Reserve || command == NpcTradeCommand.Query))
                        SetNpcTradeAdmission(pending, merged);
                PersistLocalNpcTrades();
                if (npcTradeNextSend.Count > 0)
                {
                    bool terminal = merged.localClaim == NpcTradeLocalClaim.Applied && merged.claim == NpcTradeClaim.Acknowledged;
                    if (!terminal && merged.result == null && merged.proposedResult == null)
                    {
                        terminal = true;
                        foreach (NpcTradePayment item in merged.payments)
                            if (item.stage != NpcTradePaymentStage.Cancelled) { terminal = false; break; }
                    }
                    if (terminal)
                    {
                        string prefix = merged.id.ToString("N") + ":";
                        List<string> stale = null;
                        foreach (string key in npcTradeNextSend.Keys)
                            if (key.StartsWith(prefix, StringComparison.Ordinal))
                                (stale ?? (stale = new List<string>())).Add(key);
                        if (stale != null) foreach (string key in stale) npcTradeNextSend.Remove(key);
                    }
                }
            }
            catch (Exception error) { ReportNpcInteractionError(error); }
        }
    }
}
