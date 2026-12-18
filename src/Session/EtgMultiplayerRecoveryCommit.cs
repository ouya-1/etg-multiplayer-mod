using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int ClientJournalRestoreCapacity = 8;
        private readonly Dictionary<PlayerController, ClientJournalRestore> clientJournalRestores =
            new Dictionary<PlayerController, ClientJournalRestore>();
        private readonly ClientJournalRestoreGuardCore clientJournalRestoreGuard = new ClientJournalRestoreGuardCore();
        private bool clientJournalRestoreActive { get { return clientJournalRestoreGuard.Active; } }

        private sealed class ClientJournalRestoreGuardCore
        {
            private bool journalRestoreInProgress;
            internal bool Active { get { return journalRestoreInProgress; } }

            internal void Enter()
            {
                RequireRecovery(!journalRestoreInProgress, "Client journal restoration is already in progress.");
                journalRestoreInProgress = true;
            }

            internal void Clear() { journalRestoreInProgress = false; }
        }

        private sealed class ClientJournalRestore
        {
            public readonly TeleporterPositionTicket teleporterTicket;
            public ClientJournalRestore() { teleporterTicket = new TeleporterPositionTicket(this); }
            public ClientJournalRestore(TeleporterPositionTicket ticket)
            {
                teleporterTicket = ticket;
                snapshot = new ClientRecoveryJournal { position = ticket.snapshot.position };
            }

            public PlayerController player;
            public GameManager manager;
            public object inventory, consumables, health, dungeon, data, descriptor, loading;
            public ClientRecoveryJournal journal, pending, snapshot;
            public byte[] bytes;
            public Guid wire, run, participant, host, transportParticipant, incomeId, incomeBranch;
            public uint epoch, binding, transportBinding, transportGeneration, identityBinding, identityGeneration;
            public uint hitSequence;
            public byte slot;
            public int floor, followedFloor, npcGeneration, tradeGeneration, nextDrop;
            public PeerHandle connection;
            public Peer transport, identity;
            public bool started, completed, failed, hostResume, recoveryRequired, incomeInstalled, incomeRestored;
            public bool positionPending;
            public Vector2 positionBeforeRoomReplay;
            public WalletApplication wallet, walletBefore, walletAfter;
            public List<NpcContribution> contributions;
            public PreparedNpcTradeRestore trades;
            public PlayerVitals vitals, vitalsOwner, vitalsBefore;
            public readonly Dictionary<int, PendingDrop> drops = new Dictionary<int, PendingDrop>();
            public readonly Dictionary<int, PendingDrop> oldDrops = new Dictionary<int, PendingDrop>();
            public readonly Dictionary<int, RecoveryEscrowSnapshot> oldEscrows =
                new Dictionary<int, RecoveryEscrowSnapshot>();
            public readonly Dictionary<int, RecoveryEscrowSnapshot> stagedEscrows =
                new Dictionary<int, RecoveryEscrowSnapshot>();
            public readonly HashSet<int> oldGrants = new HashSet<int>();
            public readonly List<GameObject> created = new List<GameObject>();
        }

        private sealed class RecoveryEscrowSnapshot
        {
            public LocalDrop escrow;
            public PickupObject pickup;
            public DebrisObject debris;
            public GameObject root, pickupObject;
            public PickupState state;
            public byte[] packet, stateBytes;
            public bool rejected, durable, active;
            public uint epoch;
            public int floor, retractNetId, retractAttempts;
            public float sentAt, retractAt;
        }

        private static PlayerVitals CopyRecoveryVitals(PlayerVitals source)
        {
            if (source == null) return null;
            VitalsEquipmentWire.Page page = source.equipmentPage;
            return new PlayerVitals {
                sequence = source.sequence, flags = source.flags, health = source.health,
                maximum = source.maximum, armor = source.armor, damageTaken = source.damageTaken,
                armorLost = source.armorLost, deaths = source.deaths, hitboxOffset = source.hitboxOffset,
                hitboxSize = source.hitboxSize, equipText = source.equipText,
                equipmentRevision = source.equipmentRevision, equipmentComplete = source.equipmentComplete,
                equipmentPage = page == null ? null : new VitalsEquipmentWire.Page {
                    revision = page.revision, length = page.length, index = page.index,
                    text = page.text, width = page.width },
                curse = source.curse, statusBits = source.statusBits, lastPacket = source.lastPacket };
        }

        private static bool RecoveryVitalsSame(PlayerVitals left, PlayerVitals right)
        {
            if (left == null || right == null) return ReferenceEquals(left, right);
            VitalsEquipmentWire.Page leftPage = left.equipmentPage, rightPage = right.equipmentPage;
            bool samePage = leftPage == null ? rightPage == null : rightPage != null
                && leftPage.revision == rightPage.revision && leftPage.length == rightPage.length
                && leftPage.index == rightPage.index && leftPage.text == rightPage.text
                && leftPage.width == rightPage.width;
            return left.sequence == right.sequence && left.flags == right.flags
                && left.health.Equals(right.health) && left.maximum.Equals(right.maximum)
                && left.armor.Equals(right.armor) && left.damageTaken.Equals(right.damageTaken)
                && left.armorLost.Equals(right.armorLost) && left.deaths == right.deaths
                && left.hitboxOffset.Equals(right.hitboxOffset) && left.hitboxSize.Equals(right.hitboxSize)
                && left.equipText == right.equipText && left.equipmentRevision == right.equipmentRevision
                && samePage && left.equipmentComplete == right.equipmentComplete
                && left.curse == right.curse && left.statusBits == right.statusBits
                && left.lastPacket.Equals(right.lastPacket);
        }

        private static RecoveryEscrowSnapshot CaptureRecoveryEscrow(PendingDrop drop)
        {
            RequireRecovery(drop != null && drop.packet != null && drop.state != null
                && drop.escrow != null && drop.escrow.pickup != null && drop.escrow.debris != null
                && drop.escrow.debris.gameObject != null && drop.escrow.pickup.gameObject != null,
                "Existing recovery escrow has no complete native owner.");
            return new RecoveryEscrowSnapshot {
                escrow = drop.escrow, pickup = drop.escrow.pickup, debris = drop.escrow.debris,
                root = drop.escrow.debris.gameObject, pickupObject = drop.escrow.pickup.gameObject,
                state = drop.state, packet = (byte[])drop.packet.Clone(), stateBytes = EncodePickupState(drop.state),
                rejected = drop.rejected, durable = drop.durable, active = drop.escrow.debris.gameObject.activeSelf,
                epoch = drop.escrow.epoch, floor = drop.escrow.floor,
                retractNetId = drop.retractNetId, retractAttempts = drop.retractAttempts,
                sentAt = drop.sentAt, retractAt = drop.retractAt };
        }

        private static bool RecoveryEscrowSame(PendingDrop drop, RecoveryEscrowSnapshot before)
        {
            return drop != null && ReferenceEquals(drop.escrow, before.escrow)
                && before.pickup != null && before.debris != null && before.root != null
                && before.pickupObject != null && ReferenceEquals(drop.escrow.pickup, before.pickup)
                && ReferenceEquals(drop.escrow.debris, before.debris)
                && ReferenceEquals(before.debris.gameObject, before.root)
                && ReferenceEquals(before.pickup.gameObject, before.pickupObject)
                && ReferenceEquals(drop.state, before.state) && RecoveryBytesSame(drop.packet, before.packet)
                && RecoveryBytesSame(EncodePickupState(drop.state), before.stateBytes)
                && drop.rejected == before.rejected && drop.durable == before.durable
                && before.root.activeSelf == before.active && drop.escrow.epoch == before.epoch
                && drop.escrow.floor == before.floor && drop.retractNetId == before.retractNetId
                && drop.retractAttempts == before.retractAttempts && drop.sentAt.Equals(before.sentAt)
                && drop.retractAt.Equals(before.retractAt);
        }

        private static WalletApplication CopyRecoveryWallet(WalletApplication source)
        {
            WalletApplication copy = new WalletApplication();
            InstallRecoveryWallet(copy, source);
            return copy;
        }

        private static void InstallRecoveryWallet(WalletApplication target, WalletApplication source)
        {
            target.Participant = source.Participant; target.BranchId = source.BranchId;
            target.InMemoryAppliedCommit = source.InMemoryAppliedCommit;
            target.InMemoryAppliedEarned = source.InMemoryAppliedEarned;
            target.DurableAppliedCommit = source.DurableAppliedCommit;
            target.DurableAppliedEarned = source.DurableAppliedEarned;
            target.WalletRevision = source.WalletRevision; target.Persist = source.Persist;
            target.PendingBaselineId = source.PendingBaselineId; target.DeltaSincePersist = source.DeltaSincePersist;
        }

        private static bool RecoveryWalletSame(WalletApplication left, WalletApplication right)
        {
            return left.Participant == right.Participant && left.BranchId == right.BranchId
                && left.InMemoryAppliedCommit == right.InMemoryAppliedCommit
                && left.InMemoryAppliedEarned == right.InMemoryAppliedEarned
                && left.DurableAppliedCommit == right.DurableAppliedCommit
                && left.DurableAppliedEarned == right.DurableAppliedEarned
                && left.WalletRevision == right.WalletRevision && left.Persist == right.Persist
                && left.PendingBaselineId == right.PendingBaselineId && left.DeltaSincePersist == right.DeltaSincePersist;
        }

        private static bool RecoveryBytesSame(byte[] left, byte[] right)
        {
            if (left == null || right == null || left.Length != right.Length) return false;
            for (int i = 0; i < left.Length; i++) if (left[i] != right[i]) return false;
            return true;
        }

        private ClientJournalRestore CaptureClientJournalRestore(ClientRecoveryJournal journal, PlayerController player)
        {
            WaitForIncomeRecoveryWrite();
            // runId is host-local; clients use their admitted participant and wire session.
            RequireRecovery(Instance == this && IsClient && sessionStarted && GameManager.HasInstance
                && player != null && player.inventory != null && player.carriedConsumables != null
                && player.healthHaver != null && GameManager.Instance.Dungeon != null
                && !GameManager.Instance.IsFoyer && !GameManager.Instance.IsLoadingLevel
                && wireSessionId != Guid.Empty && participantId != Guid.Empty && localOriginBinding != 0,
                "Client recovery has no current native owner.");
            Peer transport = null, identity = null;
            RequireRecovery(peers.TryGetValue(manualPeer, out transport) && transport != null
                && remotePlayers.TryGetValue(0, out identity) && identity != null
                && identity.participantId == journal.host && RemoteIdentityAdmitted(0, identity.originBinding, identity),
                "Client recovery has no admitted host connection.");
            byte[] bytes = EncodeClientJournal(journal);
            ClientJournalRestore restore = new ClientJournalRestore {
                player = player, manager = GameManager.Instance, inventory = player.inventory,
                consumables = player.carriedConsumables, health = player.healthHaver,
                dungeon = GameManager.Instance.Dungeon, data = GameManager.Instance.Dungeon.data,
                descriptor = currentFloorDescriptor, loading = clientLoadingFloor, followedFloor = lastFollowedFloor,
                hostResume = clientHostResumeRequired, recoveryRequired = clientRecoveryRequired,
                journal = journal, pending = pendingClientJournal,
                snapshot = DecodeClientJournal(bytes), bytes = bytes, wire = wireSessionId, run = runId,
                participant = participantId, host = journal.host, epoch = sessionEpoch, binding = localOriginBinding,
                slot = mySlot, floor = myFloor, connection = manualPeer, transport = transport, identity = identity,
                transportBinding = transport.originBinding, transportGeneration = transport.connectionGeneration,
                transportParticipant = transport.participantId, identityBinding = identity.originBinding,
                identityGeneration = identity.connectionGeneration, npcGeneration = npcHostJournalGeneration,
                tradeGeneration = npcTradeGeneration, wallet = LocalWallet(),
                nextDrop = nextDropId, hitSequence = nextHitSequence,
                incomeInstalled = currencyState.incomeBaselineInstalled, incomeRestored = currencyState.incomeWalletRestored,
                incomeId = currencyState.incomeBaselineId, incomeBranch = currencyState.incomeBranchAuthority,
                vitalsOwner = localVitals, vitalsBefore = CopyRecoveryVitals(localVitals) };
            RequireRecovery(restore.snapshot != null, "Could not freeze the recovery journal.");
            restore.walletBefore = CopyRecoveryWallet(restore.wallet);
            foreach (int id in completedPickupGrants) restore.oldGrants.Add(id);
            foreach (KeyValuePair<int, PendingDrop> pair in pendingDrops)
            {
                restore.oldDrops.Add(pair.Key, pair.Value);
                restore.oldEscrows.Add(pair.Key, CaptureRecoveryEscrow(pair.Value));
            }
            return restore;
        }

        // Stable native/session owner. Only a completed install may outlive its transport.
        private bool ClientJournalOwnerCurrent(ClientJournalRestore restore)
        {
            if (restore == null || Instance != this || !IsClient || !sessionStarted || !GameManager.HasInstance
                || !ReferenceEquals(GameManager.Instance, restore.manager) || restore.player == null
                || GameManager.Instance.IsFoyer || GameManager.Instance.IsLoadingLevel
                || !ReferenceEquals(GameManager.Instance.PrimaryPlayer, restore.player)
                || !ReferenceEquals(restore.player.inventory, restore.inventory)
                || !ReferenceEquals(restore.player.carriedConsumables, restore.consumables)
                || !ReferenceEquals(restore.player.healthHaver, restore.health)
                || clientHostResumeRequired != restore.hostResume || clientRecoveryRequired != restore.recoveryRequired
                || !ReferenceEquals(pendingClientJournal, restore.pending)
                || !RecoveryIdentityMatches(true, restore.slot, restore.wire, restore.run, restore.participant,
                    restore.epoch, localOriginBinding) || ParticipantForSlot(0) != restore.host) return false;
            return true;
        }

        private bool ClientJournalRestoreIdentified(ClientJournalRestore restore)
        {
            if (!ClientJournalOwnerCurrent(restore)
                || !RecoveryIdentityMatches(true, restore.slot, restore.wire, restore.run, restore.participant,
                    restore.epoch, restore.binding)
                || !restore.connection.Equals(manualPeer)) return false;
            Peer current;
            if (!peers.TryGetValue(restore.connection, out current) || !ReferenceEquals(current, restore.transport)
                || !current.handle.Equals(restore.connection) || current.assignedSlot != 0
                || current.connectionGeneration != restore.transportGeneration
                || current.originBinding != restore.transportBinding || current.participantId != restore.transportParticipant
                || !remotePlayers.TryGetValue(0, out current) || !ReferenceEquals(current, restore.identity)
                || !current.handle.Equals(restore.connection) || current.assignedSlot != 0
                || current.originBinding != restore.identityBinding || current.participantId != restore.host
                || current.connectionGeneration != restore.identityGeneration
                || !RemoteIdentityAdmitted(0, restore.identityBinding, current)) return false;
            return true;
        }

        private static bool ClientJournalPayloadCurrent(ClientJournalRestore restore)
        {
            try { return RecoveryBytesSame(restore.bytes, EncodeClientJournal(restore.journal)); }
            catch (Exception) { return false; }
        }

        private bool ClientJournalRestoreCurrent(ClientJournalRestore restore, bool checkPayload = true)
        {
            return ClientJournalRestoreIdentified(restore) && ClientJournalWorldCurrent(restore)
                && (!checkPayload || ClientJournalPayloadCurrent(restore));
        }

        private bool ClientJournalWorldCurrent(ClientJournalRestore restore)
        {
            GameManager gm = GameManager.Instance;
            return gm != null && gm.Dungeon != null
                && ReferenceEquals(gm.Dungeon, restore.dungeon) && ReferenceEquals(gm.Dungeon.data, restore.data)
                && ReferenceEquals(currentFloorDescriptor, restore.descriptor)
                && ReferenceEquals(clientLoadingFloor, restore.loading) && lastFollowedFloor == restore.followedFloor
                && myFloor == restore.floor;
        }

        private void RequireClientJournalRestore(ClientJournalRestore restore)
        {
            RequireRecovery(ClientJournalRestoreCurrent(restore),
                "Client recovery changed during native restoration.");
        }

        private bool ClientJournalRestoreCommitted(ClientRecoveryJournal journal, bool checkPayload = true)
        {
            ClientJournalRestore restore;
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            return player != null && clientJournalRestores.TryGetValue(player, out restore)
                && ReferenceEquals(restore.journal, journal) && restore.completed && !restore.failed
                && ClientJournalRestoreCurrent(restore, checkPayload);
        }

        // A completed attempt is re-anchored when the host accepts a later floor generation: the same
        // player, session, host and journal payload stay in force, the world is settled on the followed
        // generation, and every effect the commit installed is still observable. No native callback is
        // replayed while renewing, so a failed or quarantined attempt can never become renewable.
        private bool ClientJournalRestoreRenewable(ClientJournalRestore restore, ClientRecoveryJournal journal, PlayerController player)
        {
            if (restore == null || player == null || !restore.completed || restore.failed) return false;
            if (!ReferenceEquals(restore.journal, journal)) return false;
            if (!ReferenceEquals(GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null, player)) return false;
            return ClientJournalRestoreIdentified(restore) && ClientJournalFloorAdvanced(restore)
                && currencyState.incomeBaselineInstalled && ClientJournalPayloadCurrent(restore) && ClientJournalInstallCurrent(restore);
        }

        private bool ClientJournalFloorAdvanced(ClientJournalRestore restore)
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return false;
            // The receipt may only follow the world forward onto a settled, natively ready generation.
            // A descriptor swap without a generation advance, a rollback, and a floor that is still
            // loading must all refuse renewal instead of re-anchoring the attempt onto another world.
            if (clientLoadingFloor != null || lastFollowedFloor != myFloor) return false;
            if (myFloor <= restore.floor) return false;
            if (currentFloorDescriptor == null || ReferenceEquals(currentFloorDescriptor, restore.descriptor)
                || currentFloorDescriptor.epoch != sessionEpoch || currentFloorDescriptor.generation != myFloor) return false;
            return NativeFloorReady(currentFloorDescriptor);
        }

        private bool ClientJournalInstallCurrent(ClientJournalRestore restore)
        {
            // Only effects the commit itself installed and that must not be silently erased are required
            // here. Values that legitimately advance while the run continues (completed pickup grants,
            // drops the player already consumed, income branch, drop and hit counters, npc trade
            // generations) are deliberately not part of the renewal predicate, or the receipt would
            // deadlock the first time ordinary gameplay moved them.
            if (!currencyState.incomeWalletRestored || !ReferenceEquals(LocalWallet(), restore.wallet)
                || !ReferenceEquals(localVitals, restore.vitals == null ? restore.vitalsOwner : restore.vitals)) return false;
            foreach (KeyValuePair<int, PendingDrop> pair in restore.drops)
            {
                PendingDrop current;
                if (!pendingDrops.TryGetValue(pair.Key, out current)) continue;
                if (!ReferenceEquals(current, pair.Value)) return false;
                RecoveryEscrowSnapshot saved;
                if (restore.oldEscrows.TryGetValue(pair.Key, out saved) && !RecoveryEscrowSame(current, saved)) return false;
                if (restore.stagedEscrows.TryGetValue(pair.Key, out saved) && !RecoveryEscrowSame(current, saved)) return false;
            }
            return true;
        }

        // A lost completion ACK can strand a successfully installed journal on the old
        // connection. Rebinding can coincide with following a newer floor. Validate
        // both before advancing either receipt; retain the original install witnesses.
        private bool TryRebindClientJournal(ClientRecoveryJournal journal)
        {
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            ClientJournalRestore restore;
            if (player == null || !clientRecoveryRequired || clientHostResumeRequired
                || clientRecoveryCompletionActive || clientRecoveryCompletions.ContainsKey(player)
                || !clientJournalRestores.TryGetValue(player, out restore)
                || !restore.started || !restore.completed || restore.failed
                || !ReferenceEquals(restore.journal, journal) || !ReferenceEquals(pendingClientJournal, journal)
                || !ClientJournalOwnerCurrent(restore) || localOriginBinding <= restore.binding) return false;

            bool advance = myFloor > restore.floor;
            if (advance ? !ClientJournalFloorAdvanced(restore)
                : !ClientJournalWorldCurrent(restore) || clientLoadingFloor != null
                    || lastFollowedFloor != myFloor || !NativeFloorReady(currentFloorDescriptor)) return false;

            Peer transport, identity;
            if (!peers.TryGetValue(manualPeer, out transport) || transport == null
                || !transport.handle.Equals(manualPeer) || transport.assignedSlot != 0 || transport.transportRecoveryPending
                || (transport.participantId != Guid.Empty && transport.participantId != restore.host)
                || !remotePlayers.TryGetValue(0, out identity) || identity == null
                || !identity.handle.Equals(manualPeer) || identity.assignedSlot != 0 || identity.participantId != restore.host
                || !RemoteIdentityAdmitted(0, identity.originBinding, identity)
                || !ClientJournalPayloadCurrent(restore) || !ClientJournalInstallCurrent(restore)) return false;

            // Binding cancels the network income baseline, not the installed native wallet.
            // Check its saved cut without marking the replacement network baseline ready.
            if (!currencyState.incomeBaselineInstalled && (restore.wallet.BranchId != restore.snapshot.incomeBranch
                || restore.wallet.InMemoryAppliedCommit < restore.snapshot.incomeCommit
                || restore.wallet.InMemoryAppliedEarned < restore.snapshot.incomeCumulative)) return false;

            if (advance)
            {
                restore.floor = myFloor;
                restore.followedFloor = lastFollowedFloor;
                restore.descriptor = currentFloorDescriptor;
                restore.loading = clientLoadingFloor;
                restore.dungeon = GameManager.Instance.Dungeon;
                restore.data = GameManager.Instance.Dungeon.data;
            }
            restore.binding = localOriginBinding;
            restore.connection = manualPeer;
            restore.transport = transport;
            restore.transportParticipant = transport.participantId;
            restore.transportBinding = transport.originBinding;
            restore.transportGeneration = transport.connectionGeneration;
            restore.identity = identity;
            restore.identityBinding = identity.originBinding;
            restore.identityGeneration = identity.connectionGeneration;
            clientRecoveryProgress.DiscardHandshake();
            clientRecoveryGate.InvalidateHandshake(); // SendClientRecoveryHandshake mints a fresh nonce.
            clientRecoveryProgress.RequestHandshake();
            return true;
        }

        private void RenewClientJournalRestore(ClientJournalRestore previous, ClientRecoveryJournal journal, PlayerController player)
        {
            ClientJournalRestore renewed = CaptureClientJournalRestore(journal, player);
            renewed.started = true;
            renewed.completed = true;
            RequireRecovery(ClientJournalRestoreCurrent(renewed), "A renewed recovery receipt does not describe the live world.");
            clientJournalRestores[player] = renewed;
            LogBoth("Client recovery receipt renewed for floor " + renewed.floor + ".");
        }

        private void RequireRecoveryManagedInputs(ClientJournalRestore restore)
        {
            RequireClientJournalRestore(restore);
            RequireRecovery(npcHostJournalGeneration == restore.npcGeneration && npcTradeGeneration == restore.tradeGeneration
                && ReferenceEquals(LocalWallet(), restore.wallet) && RecoveryWalletSame(restore.wallet, restore.walletBefore)
                && nextDropId == restore.nextDrop && nextHitSequence == restore.hitSequence
                && currencyState.incomeBaselineInstalled == restore.incomeInstalled && currencyState.incomeWalletRestored == restore.incomeRestored
                && currencyState.incomeBaselineId == restore.incomeId && currencyState.incomeBranchAuthority == restore.incomeBranch
                && ReferenceEquals(localVitals, restore.vitalsOwner) && RecoveryVitalsSame(localVitals, restore.vitalsBefore)
                && completedPickupGrants.SetEquals(restore.oldGrants) && pendingDrops.Count == restore.oldDrops.Count,
                "Recovery managed state changed during native restoration.");
            foreach (KeyValuePair<int, PendingDrop> pair in restore.oldDrops)
            {
                PendingDrop current;
                RequireRecovery(pendingDrops.TryGetValue(pair.Key, out current) && ReferenceEquals(current, pair.Value)
                    && RecoveryEscrowSame(current, restore.oldEscrows[pair.Key]),
                    "Recovery escrow changed during native restoration.");
            }
            foreach (KeyValuePair<int, RecoveryEscrowSnapshot> pair in restore.stagedEscrows)
                RequireRecovery(RecoveryEscrowSame(restore.drops[pair.Key], pair.Value),
                    "Staged recovery escrow changed during native restoration.");
        }

        private void PrepareClientJournalCommit(ClientJournalRestore restore)
        {
            ClientRecoveryJournal snapshot = restore.snapshot;
            ValidateClientRecoveryAssets(snapshot);
            restore.contributions = PrepareNpcContributionRecords(snapshot.npcContributions);
            restore.trades = PrepareLocalNpcTrades(snapshot.npcTransactions);
            restore.walletAfter = CopyRecoveryWallet(restore.walletBefore);
            if (restore.walletAfter.BranchId != snapshot.incomeBranch)
                restore.walletAfter.Reset(restore.participant, snapshot.incomeBranch);
            restore.walletAfter.AdoptBaseline(snapshot.incomeCommit, snapshot.incomeCumulative, Guid.NewGuid());
            ReconcileIncomeJournal(restore.walletAfter);
            restore.vitals = snapshot.vitals;
            foreach (KeyValuePair<int, PendingDrop> pair in restore.oldDrops)
            {
                RecoveryDrop saved = snapshot.drops.Find(value => value.operation == pair.Key);
                PendingDrop old = pair.Value;
                RequireRecovery(saved != null && RecoveryBytesSame(old.packet, saved.packet)
                    && old.rejected == saved.rejected && old.durable && old.escrow != null
                    && old.escrow.pickup != null && old.escrow.debris != null
                    && old.escrow.epoch == restore.epoch && old.escrow.floor == snapshot.floor
                    && !old.escrow.debris.gameObject.activeSelf,
                    "Existing recovery escrow does not match the frozen journal.");
                byte[] inner = new byte[saved.packet.Length - WorldEnvelopeSize];
                Array.Copy(saved.packet, WorldEnvelopeSize, inner, 0, inner.Length);
                int id; Vector2 position;
                PickupState state = ReadPickupMessage(inner, out id, out position);
                RequireRecovery(state != null && RecoveryBytesSame(EncodePickupState(old.state), EncodePickupState(state)),
                    "Existing recovery escrow state conflicts with its saved packet.");
                restore.drops.Add(pair.Key, old);
            }
            RequireRecoveryManagedInputs(restore);
        }

        private void StageClientRecoveryDrops(ClientJournalRestore restore)
        {
            foreach (RecoveryDrop drop in restore.snapshot.drops)
            {
                if (restore.drops.ContainsKey(drop.operation)) continue;
                RequireRecoveryManagedInputs(restore);
                byte[] inner = new byte[drop.packet.Length - WorldEnvelopeSize];
                Array.Copy(drop.packet, WorldEnvelopeSize, inner, 0, inner.Length);
                int id; Vector2 position;
                PickupState state = ReadPickupMessage(inner, out id, out position);
                PickupObject source = PickupObjectDatabase.GetById(state.pickupId);
                RequireRecovery(source != null && EquipmentKind(source) == state.kind, "Missing recovery escrow asset.");
                RequireClientJournalRestore(restore);
                bool previous = spawningSharedPickup;
                DebrisObject debris;
                pickupsLocalState.spawn.Enter();
                try
                {
                    debris = LootEngine.SpawnItem(source.gameObject, restore.player.CenterPosition, Vector2.zero, 0f,
                        invalidUntilGrounded: false, doDefaultItemPoof: false, disableHeightBoost: true);
                }
                finally { pickupsLocalState.spawn.Restore(previous); }
                if (debris != null && debris.gameObject != null) restore.created.Add(debris.gameObject);
                RequireClientJournalRestore(restore);
                PickupObject pickup = debris != null ? debris.GetComponentInChildren<PickupObject>() : null;
                RequireRecovery(pickup != null, "Could not recreate the pending recovery escrow.");
                debris.gameObject.SetActive(false);
                RequireClientJournalRestore(restore);
                ApplyPickupState(pickup, state, false);
                RequireClientJournalRestore(restore);
                DetachPickupInteraction(pickup);
                RequireClientJournalRestore(restore);
                restore.drops.Add(id, new PendingDrop {
                    state = state, packet = (byte[])drop.packet.Clone(), rejected = drop.rejected, durable = true,
                    escrow = new LocalDrop { pickup = pickup, debris = debris, epoch = restore.epoch,
                        floor = restore.snapshot.floor } });
                restore.stagedEscrows.Add(id, CaptureRecoveryEscrow(restore.drops[id]));
                RequireRecovery(!restore.stagedEscrows[id].active,
                    "New recovery escrow did not remain hidden during staging.");
            }
        }

        private void CleanupClientRecoveryStage(ClientJournalRestore restore)
        {
            CancelNpcShopRecovery(restore);
            foreach (GameObject created in restore.created)
            {
                if (created == null) continue;
                try
                {
                    PickupObject pickup = created.GetComponent<PickupObject>();
                    if (restore.player != null && pickup != null) restore.player.additionalItems.Remove(pickup);
                    UnityEngine.Object.Destroy(created);
                }
                catch (Exception error) { LogBoth("Uncommitted recovery escrow cleanup failed: " + error.Message); }
            }
        }

        private void InstallClientJournalNative(ClientJournalRestore restore, bool appliedInventory)
        {
            PlayerController player = restore.player;
            if (appliedInventory && restore.snapshot.shop != null)
                RestoreNpcShopPersonal(player, restore.snapshot.shop.personal);
            RequireRecoveryManagedInputs(restore);
            StageClientRecoveryDrops(restore);
            if (appliedInventory)
                RestoreGunSoulRecoveryAppearance(player, restore.snapshot.gunSoul);
            RequireRecoveryManagedInputs(restore);
            if (restore.snapshot.floor == restore.floor)
            {
                RestoreNpcShopRecovery(restore);
                Dungeonator.DungeonData data = GameManager.Instance.Dungeon.data;
                int x = Mathf.FloorToInt(restore.snapshot.position.x), y = Mathf.FloorToInt(restore.snapshot.position.y);
                if (data.CheckInBoundsAndValid(x, y) && data[x, y].type == Dungeonator.CellType.FLOOR)
                    player.WarpToPoint(restore.snapshot.position, false, true);
                else
                {
                    restore.positionPending = true;
                    restore.positionBeforeRoomReplay = player.transform.position;
                }
                NpcOxHeldItemRecovery.Restore(restore.player, restore.snapshot.inventory.flags, restore.created,
                    NpcGiverPicked, NpcGiverRoom);
                RestoreNpcJailRecovery(restore);
                RestoreNpcOxSources(restore);
            }
        }

        // Native NPC callbacks can retire the binding or change the live inputs.
        // Recheck only after actual callbacks, before publishing any staged escrow.
        private void PublishClientJournalInstallation(ClientJournalRestore restore)
        {
            RequireRecoveryManagedInputs(restore);
            if (restore.snapshot.floor == restore.floor)
            {
                if (restore.snapshot.gunslingTasks.Count != 0)
                {
                    RestoreNpcGunslingTasks(restore);
                    RequireRecoveryManagedInputs(restore);
                }
                if (restore.snapshot.npcWinchesterGames.Count != 0)
                {
                    RestoreNpcWinchesterGames(restore);
                    RequireRecoveryManagedInputs(restore);
                }
                RestoreGunSoulPersonalSequence(restore.snapshot.gunSoul == null
                    ? 0u : restore.snapshot.gunSoul.personalSequence);
                gunSoulOnlineReceipt.RestoreJournal(restore.snapshot.gunSoulWorldSequence);
                QueueGunSoulRecoveryWorld(restore.snapshot.gunSoul, restore.snapshot.floor, restore.player);
            }
            InstallNpcContributionRecords(restore.contributions);
            InstallLocalNpcTrades(restore.trades);
            completedPickupGrants.Clear();
            foreach (int id in restore.snapshot.grants) completedPickupGrants.Add(id);
            pendingDrops.Clear();
            foreach (KeyValuePair<int, PendingDrop> pair in restore.drops) pendingDrops.Add(pair.Key, pair.Value);
            InstallRecoveryWallet(restore.wallet, restore.walletAfter);
            currencyState.InstallIncome();
            currencyState.incomeBaselinePersistence.AdoptWalletBaseline(restore.wallet);
            currencyState.SetWalletRestored(true);
            currencyState.incomeBaselinePersistence.AdoptAuthoritativeBranch(restore.snapshot.incomeBranch);
            pickupGrantAndIdentity.RestoreDropId(restore.snapshot.nextDrop);
            combatProgress.RestorePublishedHitSequence(restore.snapshot.hitSequence);
            localVitalsCheckpoint.InstallCheckpointSnapshot(restore.vitals);
            restore.player.DeathsThisRun = localVitals.deaths;
            RestoreActiveItemOrdinal(restore.snapshot.activeItemUseOrdinal);
            // Install with the item cooldowns, never on receipt renewal. A later
            // floor or a restarted host owns a different cumulative ledger.
            if (restore.snapshot.floor == restore.floor && restore.snapshot.damageWire == restore.wire)
            {
                activeEffectsState.activeUseLedger.RestoreCredit(restore.snapshot.damageGeneration,
                    restore.snapshot.damageApplied, restore.snapshot.damageSequence);
            }
            restore.completed = true;
            deferredTeleporterPosition.DeferCompleted(restore);
            LogBoth("Client recovery inventory and operation journal restored: floor=" + restore.snapshot.floor
                + " grants=" + restore.snapshot.grants.Count + " pendingDrops=" + restore.snapshot.drops.Count);
        }

        private void RestoreClientJournalTransaction(ClientRecoveryJournal journal)
        {
            clientJournalRestoreGuard.Enter();
            ClientJournalRestore restore = null;
            try
            {
                RequireRecovery(journal != null && journal.identity == participantId && journal.epoch == sessionEpoch
                    && journal.slot == mySlot && journal.host == ParticipantForSlot(0) && journal.floor <= myFloor,
                    "Recovery belongs to a different session.");
                PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
                RequireRecovery(player != null, "Client recovery player is unavailable.");
                ClientJournalRestore previous;
                if (clientJournalRestores.TryGetValue(player, out previous))
                {
                    RequireRecovery(previous.completed && !previous.failed && ReferenceEquals(previous.journal, journal),
                        "This native recovery attempt cannot be replayed.");
                    if (ClientJournalRestoreCurrent(previous) || TryRebindClientJournal(journal)) return;
                    RequireRecovery(ClientJournalRestoreRenewable(previous, journal, player),
                        "This native recovery attempt cannot be replayed.");
                    RenewClientJournalRestore(previous, journal, player);
                    return;
                }
                List<PlayerController> retired = new List<PlayerController>();
                foreach (PlayerController owner in clientJournalRestores.Keys)
                    if (owner == null) retired.Add(owner);
                foreach (PlayerController owner in retired) clientJournalRestores.Remove(owner);
                // A completed attempt belongs to the player instance that installed it. A different live
                // player must not adopt the journal and replay every native install (inventory, escrows,
                // npc records) on top of the state the first player already owns. A failed attempt is the
                // opposite case and stays retryable by a fresh player.
                foreach (KeyValuePair<PlayerController, ClientJournalRestore> holder in clientJournalRestores)
                {
                    if (holder.Value == null || !holder.Value.completed || holder.Value.failed) continue;
                    RequireRecovery(!ReferenceEquals(holder.Value.journal, journal),
                        "A completed recovery attempt cannot be adopted by another player.");
                }
                RequireRecovery(clientJournalRestores.Count < ClientJournalRestoreCapacity, "Recovery attempt capacity exhausted.");
                deferredTeleporterPosition.Cancel();
                restore = CaptureClientJournalRestore(journal, player);
                PrepareClientJournalCommit(restore);
                if (clientRecoveryInventoryPrepared || clientInventoryPreparation != null)
                    RequireClientInventoryPreparation(journal, player);
                // A native attempt is consumed even when a later phase fails or retires its owner.
                restore.started = true;
                clientJournalRestores.Add(player, restore);
                bool appliedInventory = !clientRecoveryInventoryPrepared;
                if (appliedInventory)
                {
                    ApplyRecoveryInventory(player, restore.snapshot.inventory, restore.snapshot.gunSoul);
                    RequireRecoveryManagedInputs(restore);
                    RestoreCrestRecovery(restore.snapshot.crest, player);
                }
                InstallClientJournalNative(restore, appliedInventory);
                PublishClientJournalInstallation(restore);
            }
            catch
            {
                if (restore != null && !restore.completed)
                {
                    restore.failed = true;
                    if (ClientJournalOwnerCurrent(restore)) RetainMountedCrestBindings(restore.player);
                    CleanupNpcWinchesterRestore(restore);
                    CleanupNpcGunslingRestore(restore);
                    CleanupClientRecoveryStage(restore);
                }
                throw;
            }
            finally { clientJournalRestoreGuard.Clear(); }
        }
    }
}
