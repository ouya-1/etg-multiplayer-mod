using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class CrestOfferingTransaction
        {
            public CrestOfferingFrame frame;
            public CrestDoorBinding binding;
            public readonly Dictionary<Guid, int> members = new Dictionary<Guid, int>();
            public readonly HashSet<Guid> acknowledged = new HashSet<Guid>();
            public bool queued, prepared, committed, cancelled, pendingRequest, localApplied, localPersisted;
            public float expiresAt, retryAt;
        }

        private readonly Dictionary<Guid, CrestOfferingTransaction> crestOfferings =
            new Dictionary<Guid, CrestOfferingTransaction>();
        private Dictionary<Guid, PassiveItem> crestOfferingItems = new Dictionary<Guid, PassiveItem>();
        private uint crestOfferingEpoch;

        private Guid CrestItemToken(PassiveItem item)
        {
            foreach (var known in crestOfferingItems)
                if (ReferenceEquals(known.Value, item)) return known.Key;
            Guid token = Guid.NewGuid();
            crestOfferingItems.Add(token, item);
            return token;
        }

        private Guid CurrentCrestToken()
        {
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            CathedralCrestItem item = player == null || player.passiveItems == null ? null
                : player.passiveItems.Find(value => value is CathedralCrestItem) as CathedralCrestItem;
            return CrestConversationOfferingCurrent(player, item) ? CrestItemToken(item) : Guid.Empty;
        }

        private bool RequestCrestOffering(CrestDoorBinding binding, PlayerController player, CathedralCrestItem item)
        {
            if (!recoveryRuntimeEnabled || currentFloorDescriptor == null) return false;
            if (IsClient && (!TransportReady || !HasManualPeer)) return false;
            uint request = ++environmentRequestCounter;
            if (request == 0) request = ++environmentRequestCounter;
            Vector3 position = binding.door.transform.position;
            var frame = new CrestOfferingFrame {
                command = CrestOfferingCommand.Request, operation = Guid.NewGuid(), requester = participantId,
                token = CrestItemToken(item), epoch = sessionEpoch, floor = IsClient ? myFloor : hostFloorCounter,
                door = EnvironmentId(CrestDoorWire.EnvironmentKind, binding.door), request = request,
                x = position.x, y = position.y, slot = (byte)(IsClient ? mySlot : 0) };
            var transaction = new CrestOfferingTransaction {
                frame = frame, binding = binding, pendingRequest = IsClient,
                expiresAt = Time.unscaledTime + EnvironmentRequestTotalTimeout };
            crestOfferingEpoch = sessionEpoch;
            crestOfferings.Add(frame.operation, transaction);
            binding.requestPending = true;
            binding.requestOperation = frame.operation;
            if (IsClient)
            {
                if (!PersistNpcContributionState())
                {
                    RejectCrestOffering(transaction);
                    return false;
                }
                SendRunPacket(CrestOfferingWire.Build(frame), manualPeer);
            }
            else BeginCrestOffering(transaction, 0);
            return !transaction.cancelled;
        }

        private void HandleCrestOfferingPacket(byte[] packet, PeerHandle source)
        {
            QueueRecoveryReceive(packet, source);
        }

        private void ProcessReceivedCrestOffering(byte[] packet, PeerHandle source)
        {
            CrestOfferingFrame frame;
            if (!sessionStarted || !CrestOfferingWire.TryRead(packet, out frame) || frame.epoch != sessionEpoch) return;
            CrestOfferingTransaction transaction;
            crestOfferings.TryGetValue(frame.operation, out transaction);
            if (IsClient)
            {
                if (!source.Equals(manualPeer)) return;
                if (frame.command == CrestOfferingCommand.Prepare)
                {
                    if (frame.floor != myFloor) return;
                    if (transaction == null)
                    {
                        transaction = new CrestOfferingTransaction { frame = frame,
                            expiresAt = Time.unscaledTime + EnvironmentRequestTotalTimeout };
                        crestOfferings.Add(frame.operation, transaction);
                    }
                    if (!transaction.committed && !transaction.cancelled) PrepareLocalCrestOffering(transaction);
                }
                else if (frame.command == CrestOfferingCommand.Commit && frame.offerings.ContainsKey(participantId))
                {
                    if (transaction == null)
                    {
                        transaction = new CrestOfferingTransaction { frame = frame };
                        crestOfferings.Add(frame.operation, transaction);
                    }
                    transaction.frame = frame;
                    transaction.committed = true;
                    transaction.cancelled = false;
                    transaction.pendingRequest = false;
                    ReleaseCrestRequest(transaction);
                    ApplyCrestOffering(transaction);
                }
                else if (frame.command == CrestOfferingCommand.Reject && transaction != null && !transaction.committed)
                    RejectCrestOffering(transaction);
                crestOfferingEpoch = sessionEpoch;
                return;
            }
            Peer connection;
            if (!hosting || !peers.TryGetValue(source, out connection) || connection.assignedSlot <= 0
                || frame.slot != connection.assignedSlot || connection.participantId == Guid.Empty) return;
            if (!EnsureNpcHostTransactions()) return;
            crestOfferings.TryGetValue(frame.operation, out transaction);
            if (frame.command == CrestOfferingCommand.Request)
            {
                if (frame.requester != connection.participantId) return;
                if (transaction != null)
                {
                    if (transaction.committed) SendCrestOffering(transaction, connection.participantId, CrestOfferingCommand.Commit);
                    else if (transaction.cancelled) SendCrestOffering(transaction, connection.participantId, CrestOfferingCommand.Reject);
                    return;
                }
                transaction = new CrestOfferingTransaction { frame = frame,
                    expiresAt = Time.unscaledTime + EnvironmentRequestTotalTimeout, queued = true };
                crestOfferings.Add(frame.operation, transaction);
                crestOfferingEpoch = sessionEpoch;
                if (frame.floor != hostFloorCounter || pendingHostEnvironmentCount >= PendingHostRequestCapacity
                    || connection.environmentInFlight >= PendingHostRequestPerConnection)
                {
                    RejectCrestOffering(transaction);
                    return;
                }
                var request = new PendingEnvironmentRequest {
                    crestOffering = frame, slot = connection.assignedSlot,
                    floor = hostFloorCounter, epoch = sessionEpoch,
                    connectionGeneration = connection.connectionGeneration, receivedAt = Time.unscaledTime };
                HostEnvironmentQueueFor(connection).requests.Enqueue(request);
                connection.environmentInFlight++;
                pendingHostEnvironmentCount++;
            }
            else if (frame.command == CrestOfferingCommand.Query)
            {
                if (transaction != null && transaction.committed && transaction.frame.offerings.ContainsKey(connection.participantId))
                    SendCrestOffering(transaction, connection.participantId, CrestOfferingCommand.Commit);
                else if (transaction == null || transaction.cancelled)
                    SendRunPacket(CrestOfferingWire.Build(CrestOfferingWire.Copy(frame, CrestOfferingCommand.Reject)), source);
            }
            else if (transaction != null)
            {
                if (frame.command == CrestOfferingCommand.Offer && !transaction.committed && !transaction.cancelled
                    && transaction.members.ContainsKey(connection.participantId))
                {
                    if (!transaction.frame.offerings.ContainsKey(connection.participantId))
                        transaction.frame.offerings.Add(connection.participantId, frame.token);
                    TryCommitCrestOffering(transaction);
                }
                else if (frame.command == CrestOfferingCommand.Ack && transaction.committed
                    && transaction.frame.offerings.ContainsKey(connection.participantId))
                    transaction.acknowledged.Add(connection.participantId);
                else if (frame.command == CrestOfferingCommand.Cancel && frame.requester == connection.participantId)
                {
                    if (transaction.committed) SendCrestOffering(transaction, connection.participantId, CrestOfferingCommand.Commit);
                    else RejectCrestOffering(transaction);
                }
            }
        }

        partial void TryWakeCrestDoorRoom(CrestOfferingFrame frame, ref CrestDoorBinding binding);
        partial void CheckCrestOfferingRange(CrestDoorBinding binding, CrestOfferingFrame frame, Vector2 remotePos, ref bool rejected);

        private void BeginCrestOffering(CrestOfferingTransaction transaction, int slot)
        {
            CrestOfferingFrame frame = transaction.frame;
            transaction.queued = false;
            if (!EnsureNpcHostTransactions()) { RejectCrestOffering(transaction); return; }
            if (transaction.cancelled || Time.unscaledTime >= transaction.expiresAt || frame.floor != hostFloorCounter)
            { RejectCrestOffering(transaction); return; }
            foreach (var previous in crestOfferings.Values)
                if (previous != transaction && previous.committed && previous.frame.floor == frame.floor
                    && previous.frame.door == frame.door)
                { RejectCrestOffering(transaction); return; }
            CrestDoorBinding binding = FindCrestDoor(new CrestDoorEvent { Id = frame.door, X = frame.x, Y = frame.y });
            TryWakeCrestDoorRoom(frame, ref binding);
            if (binding == null || binding.started || binding.failed || binding.queued)
            { RejectCrestOffering(transaction); return; }
            if (slot != 0)
            {
                Peer remote;
                if (!remotePlayers.TryGetValue(slot, out remote) || !remote.hasPos || remote.floor != hostFloorCounter)
                { RejectCrestOffering(transaction); return; }
                bool rangeRejected = ((Vector2)remote.netPos - new Vector2(frame.x, frame.y)).sqrMagnitude > 16f;
                CheckCrestOfferingRange(binding, frame, (Vector2)remote.netPos, ref rangeRejected);
                if (rangeRejected)
                { RejectCrestOffering(transaction); return; }
            }
            binding.queued = true;
            binding.requestOperation = frame.operation;
            transaction.binding = binding;
            transaction.members.Add(participantId, 0);
            foreach (Peer peer in peers.Values)
                if (peer.assignedSlot > 0 && peer.lastRx < PeerTimeout && peer.participantId != Guid.Empty)
                    transaction.members[peer.participantId] = peer.assignedSlot;
            if (!transaction.members.ContainsKey(frame.requester)) { RejectCrestOffering(transaction); return; }
            PrepareLocalCrestOffering(transaction);
            foreach (Guid owner in transaction.members.Keys)
                if (owner != participantId) SendCrestOffering(transaction, owner, CrestOfferingCommand.Prepare);
            TryCommitCrestOffering(transaction);
        }

        private void PrepareLocalCrestOffering(CrestOfferingTransaction transaction)
        {
            if (transaction.prepared)
            {
                if (IsClient) SendLocalCrestOffer(transaction);
                return;
            }
            if (!GameManager.HasInstance || GameManager.Instance.PrimaryPlayer == null || applyingRecovery || clientJournalRestoreActive
                || !FloorAlreadyStandsHere(currentFloorDescriptor)) return;
            if (transaction.pendingRequest && Time.unscaledTime >= transaction.expiresAt) return;
            Guid token;
            if (!transaction.frame.offerings.TryGetValue(participantId, out token))
            {
                token = CurrentCrestToken();
                if (transaction.frame.requester == participantId && token != transaction.frame.token) token = Guid.Empty;
                transaction.frame.offerings.Add(participantId, token);
            }
            if (!PersistNpcContributionState()) return;
            transaction.prepared = true;
            if (IsClient) SendLocalCrestOffer(transaction);
        }

        private void SendLocalCrestOffer(CrestOfferingTransaction transaction)
        {
            var reply = CrestOfferingWire.Copy(transaction.frame, CrestOfferingCommand.Offer);
            reply.slot = mySlot;
            reply.token = transaction.frame.offerings[participantId];
            reply.offerings.Clear();
            SendRunPacket(CrestOfferingWire.Build(reply), manualPeer);
        }

        private void TryCommitCrestOffering(CrestOfferingTransaction transaction)
        {
            if (transaction.committed || transaction.cancelled || transaction.queued) return;
            if (Time.unscaledTime >= transaction.expiresAt || transaction.frame.floor != hostFloorCounter)
            { RejectCrestOffering(transaction); return; }
            if (!transaction.prepared || transaction.frame.offerings.Count != transaction.members.Count) return;
            if (transaction.frame.offerings[transaction.frame.requester] != transaction.frame.token)
            { RejectCrestOffering(transaction); return; }
            transaction.committed = true;
            if (!PersistNpcContributionState()) { transaction.committed = false; return; }
            transaction.pendingRequest = false;
            ReleaseCrestRequest(transaction);
            ApplyCrestOffering(transaction);
            StartCommittedCrestDoor(transaction);
            foreach (Guid owner in transaction.frame.offerings.Keys)
                if (owner != participantId) SendCrestOffering(transaction, owner, CrestOfferingCommand.Commit);
        }

        private bool ApplyCrestOffering(CrestOfferingTransaction transaction)
        {
            if (transaction.localPersisted)
            {
                AcknowledgeCrestOffering(transaction);
                return true;
            }
            if (!GameManager.HasInstance || GameManager.Instance.PrimaryPlayer == null
                || applyingRecovery || clientJournalRestoreActive) return false;
            if (!transaction.localApplied)
            {
                if (!PersistNpcContributionState()) return false;
                Guid token;
                PassiveItem item;
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                if (transaction.frame.offerings.TryGetValue(participantId, out token) && token != Guid.Empty
                    && crestOfferingItems.TryGetValue(token, out item) && item != null && player.passiveItems.Contains(item))
                {
                    var offering = new CrestDoorOffering { player = player, item = item, pickupId = item.PickupObjectId };
                    List<CrestDoorOffering> previous = crestDoorOfferingScope;
                    crestDoorOfferingScope = new List<CrestDoorOffering> { offering };
                    try { player.RemovePassiveItem(item.PickupObjectId); }
                    finally { crestDoorOfferingScope = previous; }
                }
                transaction.localApplied = true;
            }
            transaction.localPersisted = PersistNpcContributionState();
            if (transaction.localPersisted) AcknowledgeCrestOffering(transaction);
            return transaction.localPersisted;
        }

        private void AcknowledgeCrestOffering(CrestOfferingTransaction transaction)
        {
            if (IsClient)
            {
                var ack = CrestOfferingWire.Copy(transaction.frame, CrestOfferingCommand.Ack);
                ack.slot = mySlot;
                ack.offerings.Clear();
                SendRunPacket(CrestOfferingWire.Build(ack), manualPeer);
            }
        }

        private void StartCommittedCrestDoor(CrestOfferingTransaction transaction)
        {
            if (IsClient || transaction.frame.floor != hostFloorCounter) return;
            CrestDoorBinding binding = FindCrestDoor(new CrestDoorEvent {
                Id = transaction.frame.door, X = transaction.frame.x, Y = transaction.frame.y });
            if (binding == null || binding.started || binding.failed) return;
            binding.queued = true;
            binding.offering = new List<CrestDoorOffering>();
            binding.dungeon.StartCoroutine((IEnumerator)CrestOpen.Invoke(binding.door, null));
        }

        private void SendCrestOffering(CrestOfferingTransaction transaction, Guid owner, CrestOfferingCommand command)
        {
            foreach (Peer peer in peers.Values)
                if (peer.participantId == owner && peer.assignedSlot > 0)
                {
                    SendRunPacket(CrestOfferingWire.Build(CrestOfferingWire.Copy(transaction.frame, command)), peer.handle);
                    return;
                }
        }

        private void ReleaseCrestRequest(CrestOfferingTransaction transaction)
        {
            foreach (CrestDoorBinding binding in crestDoorBindings)
                if (binding.requestOperation == transaction.frame.operation)
                    binding.requestPending = false;
        }

        private void RejectCrestOffering(CrestOfferingTransaction transaction)
        {
            if (transaction.committed) return;
            transaction.cancelled = true;
            transaction.pendingRequest = false;
            ReleaseCrestRequest(transaction);
            if (transaction.binding != null && transaction.binding.requestOperation == transaction.frame.operation
                && !transaction.binding.started) transaction.binding.queued = false;
            if (!IsClient)
            {
                SendCrestOffering(transaction, transaction.frame.requester, CrestOfferingCommand.Reject);
                foreach (Guid owner in transaction.members.Keys)
                    if (owner != participantId && owner != transaction.frame.requester)
                        SendCrestOffering(transaction, owner, CrestOfferingCommand.Reject);
            }
        }

        private void TickCrestOfferings(float dt)
        {
            if (clientJournalRestoreActive) return;
            if (!sessionStarted || (crestOfferingEpoch != 0 && crestOfferingEpoch != sessionEpoch))
            {
                crestOfferings.Clear();
                crestOfferingItems.Clear();
                foreach (CrestDoorBinding binding in crestDoorBindings)
                {
                    binding.requestPending = false;
                    if (!binding.started && binding.requestOperation != Guid.Empty) binding.queued = false;
                    binding.requestOperation = Guid.Empty;
                }
                crestOfferingEpoch = sessionEpoch;
                return;
            }
            if (!IsClient && !EnvironmentSceneReady() && !generationAssemblyOpen && !IsHostOrClientLoading()
                && FloorAlreadyStandsHere(currentFloorDescriptor))
                TickHostEnvironmentRequests(true);
            if (crestOfferings.Count == 0) return;
            foreach (var transaction in new List<CrestOfferingTransaction>(crestOfferings.Values))
            {
                if (transaction.cancelled) continue;
                if (!transaction.committed && Time.unscaledTime >= transaction.expiresAt)
                {
                    if (IsClient && transaction.pendingRequest)
                    {
                        var cancel = CrestOfferingWire.Copy(transaction.frame, CrestOfferingCommand.Cancel);
                        cancel.slot = mySlot;
                        SendRunPacket(CrestOfferingWire.Build(cancel), manualPeer);
                    }
                    if (!IsClient || transaction.pendingRequest) RejectCrestOffering(transaction);
                }
                if (transaction.cancelled || Time.unscaledTime < transaction.retryAt) continue;
                transaction.retryAt = Time.unscaledTime + 0.35f;
                if (transaction.committed)
                {
                    if (!transaction.localPersisted) ApplyCrestOffering(transaction);
                    StartCommittedCrestDoor(transaction);
                }
                if (IsClient)
                {
                    if (transaction.committed) continue;
                    if (transaction.frame.offerings.ContainsKey(participantId))
                    {
                        PrepareLocalCrestOffering(transaction);
                        var query = CrestOfferingWire.Copy(transaction.frame, CrestOfferingCommand.Query);
                        query.slot = mySlot;
                        SendRunPacket(CrestOfferingWire.Build(query), manualPeer);
                    }
                    else if (transaction.pendingRequest)
                        SendRunPacket(CrestOfferingWire.Build(transaction.frame), manualPeer);
                }
                else if (transaction.committed)
                {
                    foreach (Guid owner in transaction.frame.offerings.Keys)
                        if (owner != participantId && !transaction.acknowledged.Contains(owner))
                            SendCrestOffering(transaction, owner, CrestOfferingCommand.Commit);
                }
                else if (!transaction.queued)
                {
                    PrepareLocalCrestOffering(transaction);
                    foreach (Guid owner in transaction.members.Keys)
                        if (owner != participantId && !transaction.frame.offerings.ContainsKey(owner))
                            SendCrestOffering(transaction, owner, CrestOfferingCommand.Prepare);
                    TryCommitCrestOffering(transaction);
                }
            }
        }
    }
}
