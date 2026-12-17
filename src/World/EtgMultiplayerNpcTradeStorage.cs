using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly NpcTradeJournalManager npcTradeJournal = new NpcTradeJournalManager();
        private int npcTradeGeneration { get { return npcTradeJournal.Generation; } }

        private sealed class NpcTradeStorageTailState
        {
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
                        if (trade.pickupId > 0) nextPickupNetId = Math.Max(nextPickupNetId, checked(trade.pickupId + 1));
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
                if (trade.pickupId > 0) nextPickupNetId = Math.Max(nextPickupNetId, checked(trade.pickupId + 1));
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
