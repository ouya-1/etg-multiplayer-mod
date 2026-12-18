using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte RecoveryKindNpcHost = NpcHostJournalPolicy.RecoveryKind;
        private const ushort NpcHostJournalFormat = NpcHostJournalPolicy.Format;
        private bool npcHostJournalWriting
        {
            get { return npcTradeStorageTail.hostJournalWriting; }
            set { npcTradeStorageTail.hostJournalWriting = value; }
        }
        private EtgMultiplayerNpcJournalRetryCore npcJournalRetry { get { return npcTradeStorageTail.hostJournalRetry; } }
        private HostNpcJournalGenerationCore npcHostJournalClock { get { return npcTradeStorageTail.hostJournalClock; } }
        private int npcHostJournalGeneration { get { return npcHostJournalClock.Current; } }

        private sealed class HostNpcJournalGenerationCore
        {
            private int npcHostJournalGeneration;

            public int Current { get { return npcHostJournalGeneration; } }

            public void InvalidateSnapshot() { npcHostJournalGeneration++; }
        }

        private sealed class NpcHostJournal
        {
            public Guid host, branch;
            public uint epoch;
            public int floor;
            public RecoveryInventory inventory;
            public CrestRecoverySnapshot crest;
            public List<NpcContribution> records;
            public byte[] transactions = new byte[0];
        }

        private bool PersistNpcContributionState()
        {
            if (IsClient) return PersistClientRecovery();
            npcJournalRetry.MarkDirty();
            npcHostJournalClock.InvalidateSnapshot();
            return PersistNpcHostJournal();
        }

        private bool NpcHostJournalCurrent(PlayerController player, Guid host, Guid branch, uint epoch, int floor)
        {
            return !IsClient && sessionStarted && recoveryRuntimeEnabled && currentFloorDescriptor != null
                && !string.IsNullOrEmpty(recoveryDirectory) && host != Guid.Empty && branch != Guid.Empty
                && participantId == host && CurrentBranchId() == branch && sessionEpoch == epoch
                && hostFloorCounter == floor && GameManager.HasInstance && GameManager.Instance.Dungeon != null
                && !GameManager.Instance.IsLoadingLevel && player != null
                && player == GameManager.Instance.PrimaryPlayer && player.healthHaver != null
                && !settlementPending && !settlementFinalized && !ClientRecoveryBlocked && !CheckpointLocalBlocked;
        }

        private string NpcHostJournalPath(Guid host, Guid branch, uint epoch)
        {
            return Path.Combine(recoveryDirectory, "npc-host-" + host.ToString("N") + "-"
                + branch.ToString("N") + "-" + epoch.ToString("x8") + ".bin");
        }

        private bool PersistNpcHostJournal()
        {
            if (npcHostJournalWriting) return false;
            npcHostJournalWriting = true;
            try
            {
                PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
                Guid host = participantId, branch = CurrentBranchId();
                uint epoch = sessionEpoch;
                int floor = hostFloorCounter;
                int generation = npcHostJournalGeneration;
                if (!NpcHostJournalCurrent(player, host, branch, epoch, floor)) return false;
                NpcHostJournal journal = new NpcHostJournal {
                    host = host, branch = branch, epoch = epoch, floor = floor };
                journal.inventory = CaptureCrestRecoveryInventory(player, out journal.crest);
                journal.records = CaptureNpcContributions(journal.inventory);
                CaptureNpcHostTransactions(journal);
                byte[] payload = EncodeNpcHostJournal(journal);
                // Inventory serialization can call native item code. Revalidate before touching disk.
                if (!NpcHostJournalCurrent(player, host, branch, epoch, floor)) return false;
                if (!NpcHostJournalPolicy.SameGeneration(generation, npcHostJournalGeneration)) return false;
                string path = NpcHostJournalPath(host, branch, epoch);
                byte[] previous = ReadRecoveryFile(path, RecoveryKindNpcHost);
                if (File.Exists(path))
                {
                    RequireRecovery(previous != null, "Invalid existing NPC host journal; preserved.");
                    ValidateNpcHostSuccessor(DecodeNpcHostJournal(previous), journal);
                }
                if (!SameNpcHostPayload(previous, payload))
                    WriteRecoveryFile(path, RecoveryKindNpcHost, payload);
                npcJournalRetry.MarkSaved();
                return true;
            }
            catch (Exception error) { ReportNpcInteractionError(error); return false; }
            finally { npcHostJournalWriting = false; }
        }

        private static bool SameNpcHostPayload(byte[] first, byte[] second)
        {
            return NpcHostJournalPolicy.SamePayload(first, second);
        }

        private static void ValidateNpcHostJournal(NpcHostJournal journal)
        {
            RequireRecovery(journal != null && NpcHostJournalPolicy.Valid(journal.host, journal.branch, journal.epoch, journal.floor),
                "Invalid NPC host journal identity.");
            foreach (NpcTrade trade in NpcTradeCodec.DecodeOptional(journal.transactions))
                RequireRecovery(trade.host == journal.host && trade.branch == journal.branch
                    && trade.epoch == journal.epoch && trade.floor <= journal.floor, "Foreign NPC transaction authority.");
            ValidateNpcContributionInventory(journal.records, journal.host, journal.inventory);
            ValidateCrestRecovery(journal.crest, journal.inventory, journal.host, journal.epoch, journal.floor);
            foreach (NpcContribution record in journal.records)
                RequireRecovery(record.epoch == journal.epoch && record.floor <= journal.floor,
                    "NPC host journal contains foreign floor or epoch evidence.");
        }

        private static void ValidateNpcHostSuccessor(NpcHostJournal previous, NpcHostJournal next)
        {
            RequireRecovery(NpcHostJournalPolicy.IsSuccessor(previous.host, previous.branch,
                previous.epoch, previous.floor, next.host, next.branch, next.epoch, next.floor),
                "NPC host journal identity or floor regressed; preserved.");
            NpcTradeCodec.ValidateSuccessor(NpcTradeCodec.DecodeOptional(previous.transactions),
                NpcTradeCodec.DecodeOptional(next.transactions));
            if (previous.crest != null)
                NpcHostJournalPolicy.ValidateCommitments(previous.crest.transactions,
                    next.crest == null ? null : next.crest.transactions);
            foreach (NpcContribution old in previous.records)
            {
                NpcContribution current = next.records.Find(delegate(NpcContribution item) { return item.id == old.id; });
                RequireRecovery(current != null && current.participant == old.participant
                    && current.originEpoch == old.originEpoch && current.floor == old.floor
                    && current.service == old.service && current.position.x == old.position.x
                    && current.position.y == old.position.y && SameNpcEquipment(current.equipment, old.equipment)
                    && (old.operation == Guid.Empty || current.operation == old.operation)
                    && (old.rewardId < 0 || (current.rewardId == old.rewardId && current.requestedId == old.requestedId))
                    && (old.rewardEquipment == null || (current.rewardEquipment != null
                        && SameNpcEquipment(current.rewardEquipment, old.rewardEquipment)))
                    && NpcHostJournalPolicy.RetainsEvidence(old.rewardEvidence, current.rewardEvidence,
                        old.debit == NpcDebitEvidence.Prepared, current.debit == NpcDebitEvidence.Prepared),
                    "NPC host journal would lose existing evidence; preserved.");
            }
        }

        private static byte[] EncodeNpcHostJournal(NpcHostJournal journal)
        {
            ValidateNpcHostJournal(journal);
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                RecoveryPickupRefs refs = RecoveryPickupRefs.WriteHeader(writer);
                writer.Write(journal.host.ToByteArray()); writer.Write(journal.branch.ToByteArray());
                writer.Write(journal.epoch); writer.Write(journal.floor);
                byte[] inventory = EncodeRecoveryInventory(journal.inventory, refs);
                writer.Write(inventory.Length); writer.Write(inventory);
                WriteNpcContributions(writer, journal.records, refs);
                WriteNpcTradeJournal(writer, journal.transactions, refs);
                if (refs.Stamped || journal.crest != null) WriteCrestRecovery(writer, journal.crest);
                RequireRecovery(stream.Length <= MaxRecoveryBytes, "NPC host journal is too large.");
                return stream.ToArray();
            }
        }

        private static NpcHostJournal DecodeNpcHostJournal(byte[] payload)
        {
            RequireRecovery(payload != null && payload.Length <= MaxRecoveryBytes, "Invalid NPC host journal payload.");
            using (MemoryStream stream = new MemoryStream(payload, false))
            using (BinaryReader reader = new BinaryReader(stream))
            {
                RecoveryPickupRefs refs = RecoveryPickupRefs.ReadHeader(reader);
                NpcHostJournal journal = new NpcHostJournal {
                    host = new Guid(reader.ReadBytes(16)), branch = new Guid(reader.ReadBytes(16)),
                    epoch = reader.ReadUInt32(), floor = reader.ReadInt32() };
                int length = reader.ReadInt32();
                RequireRecovery(length >= 0 && length <= stream.Length - stream.Position, "Invalid NPC host inventory length.");
                journal.inventory = DecodeRecoveryInventory(reader.ReadBytes(length), refs);
                journal.records = ReadNpcContributions(reader, refs);
                journal.transactions = ReadNpcTradeJournal(reader, refs);
                RequireRecovery(!refs.Stamped || stream.Position < stream.Length, "Missing NPC host crest presence.");
                journal.crest = ReadCrestRecovery(reader);
                RequireRecovery(stream.Position == stream.Length, "Unexpected NPC host journal suffix.");
                ValidateNpcHostJournal(journal);
                return journal;
            }
        }

        partial void CaptureNpcHostTransactions(NpcHostJournal journal);

        private void TickNpcHostJournal(float dt)
        {
            if (IsClient || !sessionStarted || !npcJournalRetry.TryScheduleRetry(dt)) return;
            PersistNpcHostJournal();
        }

        private readonly NpcTradeJournalManager npcTradeJournal = new NpcTradeJournalManager();
        private int npcTradeGeneration { get { return npcTradeJournal.Generation; } }

        private sealed class NpcTradeStorageTailState
        {
            internal bool hostJournalWriting;
            internal readonly EtgMultiplayerNpcJournalRetryCore hostJournalRetry = new EtgMultiplayerNpcJournalRetryCore();
            internal readonly HostNpcJournalGenerationCore hostJournalClock = new HostNpcJournalGenerationCore();
            internal List<NpcTrade> npcTradeHostCandidate;
            internal Guid npcTradeLoadedBranch;
            internal uint npcTradeLoadedEpoch;
            internal bool npcTradeLoading, npcTradeWriting;
        }

        private readonly NpcTradeStorageTailState npcTradeStorageTail = new NpcTradeStorageTailState();

        private readonly HashSet<NpcGunPayment> npcTradeNativePayments = new HashSet<NpcGunPayment>();
        private readonly HashSet<Guid> npcTradeRecoveredClaims = new HashSet<Guid>();
        private bool npcTradeGrantActive, npcTradeHostInventoryMismatch;
        private int npcTradePersistedGeneration = -1;

        private static void ValidateNpcTradeEquipment(RecoveryEquipment equipment)
        {
            RequireRecovery(equipment != null && equipment.state != null && equipment.state.kind == 1
                && equipment.state.mergedGunIds.Count == equipment.mergedGuns.Count,
                "NPC equipment has inconsistent merged descriptors.");
            for (int i = 0; i < equipment.mergedGuns.Count; i++)
                RequireRecovery(equipment.state.mergedGunIds[i] == equipment.mergedGuns[i],
                    "NPC equipment has inconsistent merged order.");
        }

        private static byte[] EncodeNpcTradeEquipment(RecoveryEquipment equipment, RecoveryPickupRefs refs = null)
        {
            ValidateNpcTradeEquipment(equipment);
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                WriteRecoveryEquipment(writer, new List<RecoveryEquipment> { equipment }, 1, refs);
                byte[] bytes = stream.ToArray();
                RequireRecovery(bytes.Length <= NpcTradeCodec.MaxEquipment, "NPC equipment exceeds the wire bound.");
                return bytes;
            }
        }

        private static RecoveryEquipment DecodeNpcTradeEquipment(byte[] bytes, RecoveryPickupRefs refs = null)
        {
            RequireRecovery(bytes != null && bytes.Length <= NpcTradeCodec.MaxEquipment, "Missing NPC equipment receipt.");
            using (MemoryStream stream = new MemoryStream(bytes, false))
            using (BinaryReader reader = new BinaryReader(stream))
            {
                List<RecoveryEquipment> values = new List<RecoveryEquipment>();
                ReadRecoveryEquipment(reader, values, 1, 1, refs);
                RequireRecovery(values.Count == 1 && stream.Position == stream.Length, "Malformed NPC equipment receipt.");
                ValidateNpcTradeEquipment(values[0]);
                return values[0];
            }
        }

        // The running ledger always owns local-ID receipts. Only the enclosing journal's
        // reader/writer projects them; the live receipt map and its cache are independent.
        private static void WriteNpcTradeJournal(BinaryWriter writer, byte[] bytes, RecoveryPickupRefs refs)
        {
            // The client journal runs at 2 Hz, even when only position changed. Reuse the last
            // validated encoding for this directory, never a caller-owned mutable trade image.
            if (refs.storedTrades != null && NpcTradeCodec.Same(bytes, refs.localTrades))
            {
                writer.Write(refs.storedTrades.Length); writer.Write(refs.storedTrades);
                return;
            }
            byte[] snapshot = bytes == null ? null : (byte[])bytes.Clone();
            byte[] stored = NpcTradeCodec.WriteJournal(writer, snapshot, (receipt, writing) =>
                EncodeNpcTradeEquipment(DecodeNpcTradeEquipment(receipt), refs));
            refs.localTrades = snapshot; refs.storedTrades = stored;
        }

        private static byte[] ReadNpcTradeJournal(BinaryReader reader, RecoveryPickupRefs refs)
        {
            if (refs == null) return NpcTradeCodec.ReadJournal(reader);
            return NpcTradeCodec.ReadJournal(reader, (receipt, writing) =>
                EncodeNpcTradeEquipment(DecodeNpcTradeEquipment(receipt, refs)));
        }

        private Guid NpcAuthorityBranch()
        {
            // No locally derived fallback may be used as a native-debit authorization.
            return IsClient ? currencyState.incomeBranchAuthority : CurrentBranchId();
        }

        private bool NpcTradeStorageReady()
        {
            return sessionStarted && recoveryRuntimeEnabled && currentFloorDescriptor != null
                && !string.IsNullOrEmpty(recoveryDirectory) && participantId != Guid.Empty
                && NpcAuthorityBranch() != Guid.Empty && GameManager.HasInstance
                && CanUseLocalNpc(GameManager.Instance.PrimaryPlayer);
        }

        private void AssertNpcTradeInventoryCapture()
        {
            // In particular, a pickup callback must not save the new inventory with the OLD
            // claim marker. A Prepared claim on disk always describes its pre-native image.
            RequireRecovery(npcTradeNativePayments.Count == 0 && !npcTradeGrantActive && npcTradeClaimInFlight == null,
                "NPC native mutation is still in progress; inventory snapshot deferred.");
        }

        private byte[] CaptureLocalNpcTrades()
        {
            AssertNpcTradeInventoryCapture();
            return npcTradeJournal.CaptureLocal(npcTradeStorageTail.npcTradeHostCandidate, participantId);
        }

        partial void CaptureNpcHostTransactions(NpcHostJournal journal)
        {
            journal.transactions = npcTradeJournal.Encode(npcTradeStorageTail.npcTradeHostCandidate);
        }

        private void ValidateNpcTradeAssets(NpcTrade trade)
        {
            foreach (NpcTradePayment payment in trade.payments)
            {
                RecoveryEquipment equipment = DecodeNpcTradeEquipment(payment.equipment);
                RequireRecovery(PickupObjectDatabase.GetById(equipment.state.pickupId) is Gun, "Missing NPC payment gun asset.");
            }
            if (trade.result != null)
            {
                RecoveryEquipment equipment = DecodeNpcTradeEquipment(trade.result);
                RequireRecovery(PickupObjectDatabase.GetById(equipment.state.pickupId) is Gun, "Missing NPC result gun asset.");
            }
        }

        partial void RestoreNpcTradeCheckpoint(CheckpointPlayer player)
        {
            RestoreLocalNpcTrades(player.npcTransactions);
        }

        private void RestoreLocalNpcTrades(byte[] bytes)
        {
            InstallLocalNpcTrades(PrepareLocalNpcTrades(bytes));
        }

        private sealed class PreparedNpcTradeRestore
        {
            public List<NpcTrade> trades;
            public readonly HashSet<Guid> recoveredClaims = new HashSet<Guid>();
        }

        private PreparedNpcTradeRestore PrepareLocalNpcTrades(byte[] bytes)
        {
            List<NpcTrade> restored = NpcTradeCodec.DecodeOptional(bytes);
            PreparedNpcTradeRestore prepared = new PreparedNpcTradeRestore();
            NpcTradeCodec.ValidateOwner(bytes, participantId, sessionEpoch, IsClient ? myFloor : hostFloorCounter);
            foreach (NpcTrade trade in restored) ValidateNpcTradeAssets(trade);
            foreach (NpcTrade trade in restored)
            {
                // An interrupted native debit is not a new permission to invoke the action.
                foreach (NpcTradePayment payment in trade.payments)
                    if (payment.local == NpcTradeLocalPayment.Executing) payment.local = NpcTradeLocalPayment.Uncertain;
                if (trade.localClaim == NpcTradeLocalClaim.Prepared) prepared.recoveredClaims.Add(trade.id);
            }
            if (!IsClient)
            {
                List<NpcTrade> merged = npcTradeJournal.Snapshot();
                foreach (NpcTrade local in restored)
                {
                    NpcTrade authority = NpcTradeCodec.Find(merged, local.id);
                    if (authority == null && HarmlessUnreservedNpcTrade(local)) continue;
                    RequireRecovery(authority != null && NpcTradeCodec.SameIdentity(authority, local),
                        "NPC checkpoint recipient has no matching host authority.");
                    MergeNpcTradeLocalEvidence(authority, local);
                }
                restored = merged;
            }
            prepared.trades = restored;
            return prepared;
        }

        private void InstallLocalNpcTrades(PreparedNpcTradeRestore restored)
        {
            foreach (Guid id in restored.recoveredClaims) npcTradeRecoveredClaims.Add(id);
            npcTradeJournal.BeginRestore(restored.trades);
            npcTradeJournal.RecordChange();
        }

        private static void MergeNpcTradeLocalEvidence(NpcTrade target, NpcTrade local)
        {
            foreach (NpcTradePayment payment in local.payments)
            {
                NpcTradePayment next = target.Payment(payment.id);
                if (next == null && !payment.authorized
                    && (payment.local == NpcTradeLocalPayment.Waiting || payment.local == NpcTradeLocalPayment.Cancelled))
                {
                    target.payments.Add(new NpcTradePayment { id = payment.id, inventoryIndex = payment.inventoryIndex,
                        equipment = (byte[])payment.equipment.Clone(), stage = payment.stage, local = payment.local });
                    continue;
                }
                RequireRecovery(next != null && next.inventoryIndex == payment.inventoryIndex
                    && NpcTradeCodec.Same(next.equipment, payment.equipment), "NPC payment reply changed its receipt.");
                RequireRecovery(NpcTradeCodec.LocalPaymentSuccessor(next.local, payment.local),
                    "NPC local payment evidence regressed.");
                next.local = payment.local; next.authorized |= payment.authorized;
            }
            RequireRecovery(local.localClaim >= target.localClaim, "NPC local claim evidence regressed.");
            target.localClaim = local.localClaim;
        }

        // This is the actual within-branch READ consumer of kind-4 journals. It restores
        // reservations, result identities and ACK terminals before another request may commit.
        // It deliberately does not overlay the journal's inventory on an older world snapshot.
        private bool EnsureNpcHostTransactions()
        {
            if (IsClient) return false;
            Guid host = participantId, branch = CurrentBranchId();
            if (npcTradeStorageTail.npcTradeLoadedBranch == branch && npcTradeStorageTail.npcTradeLoadedEpoch == sessionEpoch) return true;
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (!NpcHostJournalCurrent(player, host, branch, sessionEpoch, hostFloorCounter)) return false;
            if (npcTradeStorageTail.npcTradeLoading || npcTradeStorageTail.npcTradeWriting) return false;
            npcTradeStorageTail.npcTradeLoading = true;
            try
            {
                uint epoch = sessionEpoch; int floor = hostFloorCounter; int generation = npcTradeGeneration;
                object dungeon = GameManager.Instance.Dungeon;
                string path = NpcHostJournalPath(host, branch, epoch);
                if (File.Exists(path))
                {
                    byte[] bytes = ReadRecoveryFile(path, RecoveryKindNpcHost);
                    RequireRecovery(bytes != null, "Existing NPC host journal is invalid; not replaced.");
                    NpcHostJournal journal = DecodeNpcHostJournal(bytes);
                    RequireRecovery(journal.host == host && journal.branch == branch && journal.epoch == epoch
                        && journal.floor <= floor, "NPC host journal belongs to another world.");
                    List<NpcTrade> restored = NpcTradeCodec.DecodeOptional(journal.transactions);
                    foreach (NpcTrade trade in restored) ValidateNpcTradeAssets(trade);
                    RecoveryInventory currentInventory = CaptureRecoveryInventory(player);
                    byte[] inventory = EncodeRecoveryInventory(currentInventory);
                    if (!NpcHostJournalCurrent(player, host, branch, epoch, floor) || generation != npcTradeGeneration
                        || !ReferenceEquals(dungeon, GameManager.Instance.Dungeon)) return false;
                    // Query remains available. New native mutations cannot use a mixed-vintage
                    // host inventory; a coherent checkpoint continuation creates its own branch.
                    npcTradeHostInventoryMismatch = journal.floor != floor
                        || !NpcTradeCodec.Same(inventory, EncodeRecoveryInventory(journal.inventory));
                    RequireRecovery(npcContributions.Count == 0 || SameNpcHostPayload(
                        EncodeNpcHostJournal(new NpcHostJournal { host = journal.host, branch = journal.branch,
                            epoch = journal.epoch, floor = journal.floor, inventory = journal.inventory,
                            records = CaptureNpcContributions(currentInventory), transactions = journal.transactions,
                            crest = journal.crest }), EncodeNpcHostJournal(journal)),
                        "Runtime NPC evidence conflicts with the durable branch.");
                    if (npcContributions.Count == 0) RestoreNpcContributionRecords(journal.records);
                    npcTradeJournal.BeginRestore(restored);
                    foreach (NpcTrade trade in npcTradeJournal)
                    {
                        pickupGrantAndIdentity.ObserveTradePickup(trade.pickupId);
                        if (trade.participant != participantId) continue;
                        foreach (NpcTradePayment payment in trade.payments)
                            if (payment.local == NpcTradeLocalPayment.Executing) payment.local = NpcTradeLocalPayment.Uncertain;
                        if (trade.localClaim == NpcTradeLocalClaim.Prepared) npcTradeRecoveredClaims.Add(trade.id);
                    }
                    RestoreCrestTransactions(journal.crest);
                }
                npcTradeStorageTail.npcTradeLoadedBranch = branch; npcTradeStorageTail.npcTradeLoadedEpoch = epoch; npcTradeJournal.RecordChange();
                return true;
            }
            catch (Exception error) { ReportNpcInteractionError(error); return false; }
            finally { npcTradeStorageTail.npcTradeLoading = false; }
        }

        private bool PersistLocalNpcTrades()
        {
            if (!NpcTradeStorageReady() || npcTradeNativePayments.Count != 0 || npcTradeGrantActive
                || npcTradeClaimInFlight != null) return false;
            int generation = npcTradeGeneration;
            if (IsClient && generation == npcTradePersistedGeneration) return true;
            bool saved;
            if (IsClient) saved = PersistClientRecovery();
            else
            {
                if (!EnsureNpcHostTransactions() || npcTradeHostInventoryMismatch) return false;
                generation = npcTradeGeneration;
                if (generation == npcTradePersistedGeneration) return true;
                saved = PersistNpcContributionState();
            }
            if (!saved || generation != npcTradeGeneration) return false;
            npcTradePersistedGeneration = generation;
            return true;
        }

        private bool CommitNpcHostTransactions(List<NpcTrade> candidate)
        {
            if (!EnsureNpcHostTransactions() || npcTradeStorageTail.npcTradeWriting || npcTradeHostInventoryMismatch) return false;
            npcTradeStorageTail.npcTradeWriting = true;
            uint epoch = sessionEpoch; Guid host = participantId, branch = CurrentBranchId();
            int generation = npcTradeGeneration, floor = hostFloorCounter;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            object dungeon = GameManager.Instance.Dungeon;
            try
            {
                npcTradeJournal.ValidateSuccessor(candidate);
                npcTradeStorageTail.npcTradeHostCandidate = candidate;
                if (!PersistNpcContributionState()) return false;
                if (!NpcHostJournalCurrent(player, host, branch, epoch, floor) || generation != npcTradeGeneration
                    || !ReferenceEquals(dungeon, GameManager.Instance.Dungeon))
                {
                    // The atomic write may have succeeded. Force the read consumer before any
                    // subsequent decision instead of continuing from the pre-write RAM table.
                    npcTradeStorageTail.npcTradeLoadedBranch = Guid.Empty; npcTradeStorageTail.npcTradeLoadedEpoch = 0;
                    return false;
                }
                if (!npcTradeJournal.TryPublish(generation, candidate)) return false;
                npcTradePersistedGeneration = npcTradeGeneration;
                return true;
            }
            catch (Exception error) { ReportNpcInteractionError(error); return false; }
            finally { npcTradeStorageTail.npcTradeHostCandidate = null; npcTradeStorageTail.npcTradeWriting = false; }
        }

        private byte[] CaptureHostNpcTrades()
        {
            AssertNpcTradeInventoryCapture();
            RequireRecovery(!npcTradeHostInventoryMismatch && !npcTradeStorageTail.npcTradeWriting,
                "NPC host authority is not ready for a coherent checkpoint.");
            if (sessionStarted && !string.IsNullOrEmpty(recoveryDirectory)
                && File.Exists(NpcHostJournalPath(participantId, CurrentBranchId(), sessionEpoch)))
                RequireRecovery(EnsureNpcHostTransactions(), "NPC host journal has not been consumed.");
            return npcTradeJournal.Encode();
        }

        private void RestoreHostNpcTrades(HostCheckpoint checkpoint)
        {
            List<NpcTrade> restored = NpcTradeCodec.DecodeOptional(checkpoint.npcTransactions);
            Guid branch = CurrentBranchId();
            foreach (NpcTrade trade in restored)
            {
                RequireRecovery(trade.host == participantId && trade.floor < checkpoint.floor.generation,
                    "NPC authority checkpoint belongs to another host or floor.");
                trade.epoch = sessionEpoch; trade.branch = branch;
                foreach (NpcTradePayment payment in trade.payments)
                    if (payment.stage == NpcTradePaymentStage.Reserved)
                    {
                        payment.stage = payment.authorized ? NpcTradePaymentStage.Uncertain : NpcTradePaymentStage.Cancelled;
                        if (!payment.authorized) payment.local = NpcTradeLocalPayment.Cancelled;
                    }
            }
            npcTradeJournal.BeginRestore(restored); npcTradeStorageTail.npcTradeLoadedEpoch = sessionEpoch; npcTradeStorageTail.npcTradeLoadedBranch = branch;
            checkpoint.npcTransactions = NpcTradeCodec.Encode(restored);
            checkpoint.incomeBranch = branch;
            foreach (NpcTrade trade in restored)
                pickupGrantAndIdentity.ObserveTradePickup(trade.pickupId);
            npcTradeHostInventoryMismatch = false; npcTradeJournal.RecordChange();
            foreach (CheckpointPlayer player in checkpoint.players.Values)
            {
                List<NpcTrade> local = NpcTradeCodec.DecodeOptional(player.npcTransactions);
                foreach (NpcTrade trade in local)
                {
                    trade.epoch = sessionEpoch; trade.branch = branch;
                    NpcTrade authority = npcTradeJournal.Find(trade.id);
                    RequireRecovery((authority != null && NpcTradeCodec.SameIdentity(authority, trade))
                        || HarmlessUnreservedNpcTrade(trade),
                        "NPC participant checkpoint is not represented by host authority.");
                }
                player.npcTransactions = NpcTradeCodec.Encode(local);
            }
        }

        partial void ResetNpcTransactions()
        {
            npcTradeJournal.ClearTransactions(); npcTradeStorageTail.npcTradeHostCandidate = null;
            npcTradeNativePayments.Clear(); npcTradeRecoveredClaims.Clear();
            npcTradeStorageTail.npcTradeLoadedBranch = Guid.Empty; npcTradeStorageTail.npcTradeLoadedEpoch = 0;
            npcTradeHostInventoryMismatch = false; npcTradeJournal.RecordChange();
            ResetNpcTradeRuntime();
        }
    }
}
