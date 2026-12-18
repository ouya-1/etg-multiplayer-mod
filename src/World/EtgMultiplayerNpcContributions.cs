using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        partial void CompleteNpcContributionReward(NpcRewardOrigin origin, DebrisObject result, Exception failure)
        {
            if (origin.operation == Guid.Empty) return;
            List<NpcContribution> records = new List<NpcContribution>();
            foreach (NpcContribution record in npcContributions)
                if (record.operation == origin.operation) records.Add(record);
            if (records.Count == 0) return;
            try
            {
                NpcRewardReceiptPolicy.RequireReturnedDebris(origin.debris, result, origin.pickup, failure);
                foreach (NpcContribution record in records)
                    NpcRewardReceiptPolicy.RequireObservation(record.rewardEvidence, record.reward, origin.pickup, record.rewardId);
                RecoveryEquipment equipment = CaptureRecoveryEquipment(origin.pickup);
                // Validate and detach the snapshot before publishing it to any contribution.
                using (MemoryStream stream = new MemoryStream())
                {
                    WriteRecoveryEquipment(new BinaryWriter(stream), new List<RecoveryEquipment> { equipment }, 1);
                    stream.Position = 0;
                    List<RecoveryEquipment> copy = new List<RecoveryEquipment>();
                    ReadRecoveryEquipment(new BinaryReader(stream), copy, 1, 1);
                    equipment = copy[0];
                }
                if (!NpcRewardOriginCurrent(origin))
                    throw new InvalidOperationException("NPC reward context changed during result serialization.");
                foreach (NpcContribution record in records)
                {
                    record.rewardEquipment = equipment;
                    record.rewardEvidence = NpcRewardReceiptPolicy.Completion(true);
                }
                CaptureAuthorizedNpcResult(origin, equipment);
            }
            catch (Exception e)
            {
                // This is evidence, not an instruction to retry, refund, or grant the item.
                foreach (NpcContribution record in records) record.rewardEvidence = NpcRewardReceiptPolicy.Completion(false);
                ReportNpcInteractionError(e);
            }
            PersistNpcRewardReceipt();
            QueueNpcRewardDelivery(origin);
        }

        partial void CaptureAuthorizedNpcResult(NpcRewardOrigin origin, RecoveryEquipment equipment);
        partial void QueueNpcRewardDelivery(NpcRewardOrigin origin);
        partial void HandleAuthorizedNpcGrounded(PickupObject pickup, DebrisObject debris, ref bool handled);
        partial void RouteAuthorizedNpcReward(NpcRewardDelivery delivery, ref bool handled);
        partial void AuthorizedNpcRewardGate(PickupObject pickup, ref bool handled, ref bool blocked);

        private void MarkNpcRewardUncertain(Guid operation)
        {
            foreach (NpcContribution record in npcContributions)
                if (record.operation == operation) record.rewardEvidence = NpcRewardReceiptPolicy.Completion(false);
            PersistNpcRewardReceipt();
        }

        private void PersistNpcRewardReceipt()
        {
            if (!PersistNpcContributionState())
                ReportNpcInteractionError(new IOException("NPC result receipt write deferred; no delivery or refund authorized."));
        }

        private void FlushNpcRewardReceipt(PickupObject pickup)
        {
            try
            {
                foreach (NpcContribution record in npcContributions)
                    if (ReferenceEquals(record.reward, pickup))
                    {
                        // GroundedLocalDrop has removed its transient entry; other pending drops
                        // may still defer the write to the existing periodic recovery capture.
                        PersistNpcRewardReceipt();
                        return;
                    }
            }
            catch (Exception e) { ReportNpcInteractionError(e); }
        }

        private static void WriteNpcRewardEvidence(BinaryWriter writer, NpcContribution record, RecoveryPickupRefs refs)
        {
            bool hasEquipment = record.rewardEquipment != null;
            string error = NpcRewardReceiptPolicy.SerializationError(record.rewardEvidence, record.rewardId, record.requestedId,
                record.operation, hasEquipment, hasEquipment && record.rewardEquipment.state != null
                    && record.rewardEquipment.state.pickupId == record.rewardId);
            RequireRecovery(error == null, error);
            writer.Write((byte)record.rewardEvidence);
            WriteRecoveryEquipment(writer, hasEquipment ? new List<RecoveryEquipment> { record.rewardEquipment }
                : new List<RecoveryEquipment>(), 1, refs);
        }

        private static void ReadNpcRewardEvidence(BinaryReader reader, NpcContribution record, RecoveryPickupRefs refs)
        {
            record.rewardEvidence = (NpcRewardEvidence)reader.ReadByte();
            List<RecoveryEquipment> equipment = new List<RecoveryEquipment>();
            ReadRecoveryEquipment(reader, equipment, 1, 1, refs);
            record.rewardEquipment = equipment.Count == 0 ? null : equipment[0];
        }

        private static void ValidateNpcRewardGroups(List<NpcContribution> records)
        {
            Dictionary<Guid, NpcContribution> operations = new Dictionary<Guid, NpcContribution>();
            foreach (NpcContribution record in records)
            {
                if (record.operation == Guid.Empty) continue;
                NpcContribution first;
                if (!operations.TryGetValue(record.operation, out first)) { operations.Add(record.operation, record); continue; }
                RequireRecovery(NpcRewardReceiptPolicy.Consistent(NpcReceiptOperation(first), NpcReceiptOperation(record),
                    first.rewardEquipment != null, record.rewardEquipment != null)
                    && (first.rewardEquipment == null || SameNpcEquipment(first.rewardEquipment, record.rewardEquipment)),
                    "NPC operation has inconsistent reward evidence.");
            }
        }

        private static NpcRewardReceiptPolicy.Operation NpcReceiptOperation(NpcContribution record)
        {
            return new NpcRewardReceiptPolicy.Operation { participant = record.participant, service = record.service,
                originEpoch = record.originEpoch, floor = record.floor, requestedId = record.requestedId,
                rewardId = record.rewardId, evidence = record.rewardEvidence };
        }

        private const int MaxNpcContributions = 256;
        private enum NpcDebitEvidence : byte { Prepared, Removed, Uncertain }

        private sealed class NpcContribution
        {
            public Guid id, participant, operation;
            public uint epoch, originEpoch;
            public int floor, inventoryIndex, requestedId = -1, rewardId = -1;
            public byte service;
            public Vector2 position;
            public NpcDebitEvidence debit;
            public RecoveryEquipment equipment;
            public NpcRewardEvidence rewardEvidence;
            public RecoveryEquipment rewardEquipment;
            // Runtime references are never reconstructed from pickup IDs or NPC positions.
            public NpcGunPayment payment;
            public PickupObject reward;
        }

        private sealed class NpcContributionBinding
        {
            public Guid operation;
            public int generation;
            public readonly List<NpcContribution> records = new List<NpcContribution>();
        }

        private readonly List<NpcContribution> npcContributions = new List<NpcContribution>();
        private readonly Dictionary<object, NpcContributionBinding> npcContributionRoutines =
            new Dictionary<object, NpcContributionBinding>();
        private bool npcContributionHooksReady;

        private void InstallNpcContributionHooks(Harmony harmony)
        {
            // GunberMuncherController runs per-player via NpcPersonalRewardSource; only WitchCauldronController
            // participates in cross-player contribution tracking.
            harmony.Patch(AccessTools.Method(typeof(WitchCauldronController), "DelayedItemSpawn",
                new Type[] { typeof(GameObject), typeof(float) }),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcContributionRoutinePostfix"));
            npcContributionHooksReady = true;
        }

        partial void BeginNpcContribution(NpcGunPayment payment, ref bool admitted)
        {
            admitted = false;
            if (!npcContributionHooksReady || participantId == Guid.Empty) return;
            if (npcContributions.Count >= MaxNpcContributions)
            {
                ReportNpcInteractionError(new InvalidOperationException("NPC contribution capacity reached; unresolved records retained."));
                return;
            }
            // PersistClientRecovery's no-op success outside an initialized client is not durability.
            if (IsClient && (!recoveryRuntimeEnabled || currentFloorDescriptor == null)) return;
            Component owner = payment.owner as Component;
            if (owner == null) return;
            NpcContribution record = new NpcContribution {
                id = Guid.NewGuid(), participant = participantId, epoch = payment.epoch,
                originEpoch = payment.epoch, floor = payment.floor,
                service = (byte)(payment.owner is GunberMuncherController ? 1 : 2),
                position = owner.transform.position, inventoryIndex = payment.inventory.AllGuns.IndexOf(payment.gun),
                equipment = CaptureRecoveryEquipment(payment.gun), payment = payment };
            bool authorized = true;
            BindAuthorizedNpcContribution(payment, record, ref authorized);
            if (!authorized) return;
            npcContributions.Add(record);
            if (!PersistNpcContributionState()) return;
            // Native callbacks during serialization must not silently change the admitted payment.
            admitted = NpcGunPaymentCurrent(payment) && ReferenceEquals(payment.player.CurrentGun, payment.gun)
                && NpcHasExactGun(payment.inventory, payment.gun);
        }

        partial void FinishNpcContribution(NpcGunPayment payment, bool uncertain)
        {
            foreach (NpcContribution record in npcContributions)
                if (ReferenceEquals(record.payment, payment))
                {
                    record.debit = uncertain ? NpcDebitEvidence.Uncertain : NpcDebitEvidence.Removed;
                    if (!PersistNpcContributionState())
                        ReportNpcInteractionError(new IOException("NPC contribution journal write failed; outcome retained, not refunded."));
                    return;
                }
        }

        public static void NpcContributionRoutinePostfix(UnityEngine.Object __instance, IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.npcContributionHooksReady || __result == null) return;
            try { plugin.BindNpcContributionRoutine(__instance, __result); }
            catch (Exception e) { plugin.ReportNpcInteractionError(e); }
        }

        private void BindNpcContributionRoutine(UnityEngine.Object owner, object routine)
        {
            if (npcContributionRoutines.ContainsKey(routine) || npcContributionRoutines.Count >= MaxNpcContributions) return;
            NpcContributionBinding binding = new NpcContributionBinding {
                operation = Guid.NewGuid(), generation = npcRewardOriginGeneration };
            foreach (NpcContribution record in npcContributions)
            {
                NpcGunPayment payment = record.payment;
                if (payment == null || !ReferenceEquals(payment.owner, owner) || record.operation != Guid.Empty
                    || !payment.removed || record.debit == NpcDebitEvidence.Uncertain
                    || !NpcGunPaymentCurrent(payment)) continue;
                // A Witch factory must be inside its exact payment, not merely on the same cauldron.
                if (owner is WitchCauldronController && !ReferenceEquals(npcGunPayment, payment)) continue;
                binding.records.Add(record);
            }
            if (binding.records.Count == 0) return;
            bool authorized = true;
            BindAuthorizedNpcOperation(binding, ref authorized);
            if (!authorized) return;
            npcContributionRoutines.Add(routine, binding);
            foreach (NpcContribution record in binding.records) record.operation = binding.operation;
            if (!PersistNpcContributionState())
                ReportNpcInteractionError(new IOException("NPC reward binding journal write failed; no delivery authority inferred."));
        }

        partial void BindNpcRewardContribution(NpcRewardOrigin origin, object routine)
        {
            NpcContributionBinding binding;
            if (!npcContributionRoutines.TryGetValue(routine, out binding)
                || binding.generation != npcRewardOriginGeneration) return;
            PlayerController player = null;
            foreach (NpcContribution record in binding.records)
            {
                NpcGunPayment payment = record.payment;
                if (payment == null || record.debit != NpcDebitEvidence.Removed || !NpcGunPaymentCurrent(payment)
                    || !ReferenceEquals(payment.owner, origin.owner) || record.operation != binding.operation
                    || (player != null && !ReferenceEquals(player, payment.player))) return;
                player = payment.player;
            }
            if (origin.player != null && !ReferenceEquals(origin.player, player)) return;
            origin.player = player;
            origin.operation = binding.operation;
        }

        partial void RecordNpcContributionReward(NpcRewardOrigin origin)
        {
            if (origin.operation == Guid.Empty) return;
            foreach (NpcContribution record in npcContributions)
                if (record.operation == origin.operation)
                {
                    NpcRewardReceiptPolicy.Observation decision = NpcRewardReceiptPolicy.Observe(
                        record.rewardId, record.reward, origin.pickup, record.rewardEvidence);
                    if (decision == NpcRewardReceiptPolicy.Observation.Conflict)
                    {
                        MarkNpcRewardUncertain(origin.operation);
                        throw new InvalidOperationException("NPC operation produced another reward instance; first outcome retained.");
                    }
                    if (decision == NpcRewardReceiptPolicy.Observation.Skip) continue;
                    record.requestedId = origin.requestedId;
                    record.rewardId = origin.pickup.PickupObjectId;
                    record.reward = origin.pickup;
                    record.rewardEvidence = NpcRewardEvidence.Observed;
                }
            if (!PersistNpcContributionState())
                ReportNpcInteractionError(new IOException("NPC observed reward journal write failed; no retry inferred."));
        }

        private List<NpcContribution> CaptureNpcContributions(RecoveryInventory inventory)
        {
            List<NpcContribution> snapshot = new List<NpcContribution>();
            foreach (NpcContribution record in npcContributions)
            {
                NpcContribution copy = CopyNpcContribution(record);
                // A prepared entry may be captured by another observer during native removal.
                // Its index is meaningful only in THIS inventory snapshot, never after restore.
                if (copy.debit == NpcDebitEvidence.Prepared && record.payment != null)
                {
                    NpcGunPayment payment = record.payment;
                    copy.inventoryIndex = payment.inventory.AllGuns.IndexOf(payment.gun);
                    if (!NpcGunPaymentCurrent(payment) || copy.inventoryIndex < 0
                        || copy.inventoryIndex >= inventory.guns.Count
                        || !SameNpcEquipment(copy.equipment, inventory.guns[copy.inventoryIndex]))
                    {
                        copy.inventoryIndex = -1;
                        copy.debit = NpcDebitEvidence.Uncertain;
                    }
                }
                else copy.inventoryIndex = -1;
                snapshot.Add(copy);
            }
            return snapshot;
        }

        private static bool SameNpcEquipment(RecoveryEquipment first, RecoveryEquipment second)
        {
            using (MemoryStream a = new MemoryStream())
            using (MemoryStream b = new MemoryStream())
            using (BinaryWriter aw = new BinaryWriter(a))
            using (BinaryWriter bw = new BinaryWriter(b))
            {
                WriteRecoveryEquipment(aw, new List<RecoveryEquipment> { first }, 1);
                WriteRecoveryEquipment(bw, new List<RecoveryEquipment> { second }, 1);
                byte[] left = a.ToArray(), right = b.ToArray();
                if (left.Length != right.Length) return false;
                for (int i = 0; i < left.Length; i++) if (left[i] != right[i]) return false;
                return true;
            }
        }

        private static NpcContribution CopyNpcContribution(NpcContribution source)
        {
            // Round-trip a single record so saved journals cannot alias mutable runtime records.
            using (MemoryStream stream = new MemoryStream())
            {
                WriteNpcContributions(new BinaryWriter(stream), new List<NpcContribution> { source });
                stream.Position = 0;
                return ReadNpcContributions(new BinaryReader(stream))[0];
            }
        }

        private static void WriteNpcContributions(BinaryWriter writer, List<NpcContribution> records,
            RecoveryPickupRefs refs = null)
        {
            RequireRecovery(records != null && records.Count <= MaxNpcContributions, "Too many NPC contributions.");
            writer.Write((ushort)records.Count);
            HashSet<Guid> ids = new HashSet<Guid>();
            foreach (NpcContribution record in records)
            {
                RequireRecovery(record != null && record.id != Guid.Empty && ids.Add(record.id)
                    && record.participant != Guid.Empty && record.epoch != 0 && record.originEpoch != 0 && record.floor > 0
                    && record.floor <= ushort.MaxValue && (record.service == 1 || record.service == 2)
                    && (byte)record.debit <= (byte)NpcDebitEvidence.Uncertain
                    && record.inventoryIndex >= -1 && record.inventoryIndex < 128
                    && IsFinite(record.position.x) && IsFinite(record.position.y)
                    && record.requestedId >= -1 && record.requestedId <= ushort.MaxValue
                    && record.rewardId >= -1 && record.rewardId <= ushort.MaxValue
                    && (record.rewardId < 0 || record.operation != Guid.Empty),
                    "Invalid NPC contribution.");
                writer.Write(record.id.ToByteArray()); writer.Write(record.participant.ToByteArray());
                writer.Write(record.operation.ToByteArray()); writer.Write(record.epoch);
                writer.Write(record.originEpoch); writer.Write(record.floor);
                writer.Write(record.service); writer.Write((byte)record.debit); writer.Write(record.inventoryIndex);
                writer.Write(record.position.x); writer.Write(record.position.y);
                writer.Write(refs == null || record.requestedId == -1 ? record.requestedId : refs.WriteId(record.requestedId));
                writer.Write(refs == null || record.rewardId == -1 ? record.rewardId : refs.WriteId(record.rewardId));
                WriteRecoveryEquipment(writer, new List<RecoveryEquipment> { record.equipment }, 1, refs);
                WriteNpcRewardEvidence(writer, record, refs);
            }
            ValidateNpcRewardGroups(records);
        }

        private static List<NpcContribution> ReadNpcContributions(BinaryReader reader, RecoveryPickupRefs refs = null)
        {
            int count = reader.ReadUInt16();
            RequireRecovery(count <= MaxNpcContributions, "Too many NPC contributions.");
            List<NpcContribution> result = new List<NpcContribution>();
            for (int i = 0; i < count; i++)
            {
                NpcContribution record = new NpcContribution {
                    id = new Guid(reader.ReadBytes(16)), participant = new Guid(reader.ReadBytes(16)),
                    operation = new Guid(reader.ReadBytes(16)), epoch = reader.ReadUInt32(),
                    originEpoch = reader.ReadUInt32(), floor = reader.ReadInt32(),
                    service = reader.ReadByte(), debit = (NpcDebitEvidence)reader.ReadByte(),
                    inventoryIndex = reader.ReadInt32(),
                    position = new Vector2(reader.ReadSingle(), reader.ReadSingle()),
                    requestedId = reader.ReadInt32(), rewardId = reader.ReadInt32() };
                if (refs != null)
                {
                    if (record.requestedId != -1) record.requestedId = refs.ReadId(record.requestedId);
                    if (record.rewardId != -1) record.rewardId = refs.ReadId(record.rewardId);
                }
                List<RecoveryEquipment> equipment = new List<RecoveryEquipment>();
                ReadRecoveryEquipment(reader, equipment, 1, 1, refs);
                RequireRecovery(equipment.Count == 1, "Missing NPC contribution equipment.");
                record.equipment = equipment[0];
                ReadNpcRewardEvidence(reader, record, refs);
                result.Add(record);
            }
            using (MemoryStream validation = new MemoryStream())
                WriteNpcContributions(new BinaryWriter(validation), result);
            return result;
        }

        private static void ValidateNpcContributionJournal(ClientRecoveryJournal journal)
        {
            ValidateNpcContributionInventory(journal.npcContributions, journal.identity, journal.inventory);
            foreach (NpcContribution record in journal.npcContributions)
                RequireRecovery(record.epoch == journal.epoch && record.floor <= journal.floor,
                    "NPC contribution belongs to another journal.");
        }

        private static void ValidateNpcContributionInventory(List<NpcContribution> records,
            Guid identity, RecoveryInventory inventory)
        {
            RequireRecovery(inventory != null, "Missing NPC contribution inventory.");
            using (MemoryStream validation = new MemoryStream())
                WriteNpcContributions(new BinaryWriter(validation), records);
            foreach (NpcContribution record in records)
            {
                RequireRecovery(record.participant == identity, "NPC contribution belongs to another participant.");
                if (record.debit == NpcDebitEvidence.Prepared)
                    RequireRecovery(record.inventoryIndex >= 0 && record.inventoryIndex < inventory.guns.Count
                        && SameNpcEquipment(record.equipment, inventory.guns[record.inventoryIndex]),
                        "Prepared NPC contribution does not match the saved inventory.");
                else RequireRecovery(record.inventoryIndex == -1, "Completed NPC contribution has an inventory index.");
            }
        }

        private void RestoreNpcContributions(ClientRecoveryJournal journal)
        {
            RestoreNpcContributionRecords(journal.npcContributions);
        }

        private void RestoreNpcContributionRecords(List<NpcContribution> records)
        {
            InstallNpcContributionRecords(PrepareNpcContributionRecords(records));
        }

        private static List<NpcContribution> PrepareNpcContributionRecords(List<NpcContribution> records)
        {
            List<NpcContribution> restored = new List<NpcContribution>();
            foreach (NpcContribution record in records)
            {
                NpcContribution copy = CopyNpcContribution(record);
                // No runtime owner/gun/routine is inferred from IDs, coordinates, or a prior process.
                if (copy.debit == NpcDebitEvidence.Prepared) copy.debit = NpcDebitEvidence.Uncertain;
                copy.inventoryIndex = -1;
                restored.Add(copy);
            }
            return restored;
        }

        private void InstallNpcContributionRecords(List<NpcContribution> restored)
        {
            npcContributions.Clear();
            npcContributions.AddRange(restored);
            npcContributionRoutines.Clear();
            npcHostJournalClock.InvalidateSnapshot();
        }

        partial void BindAuthorizedNpcContribution(NpcGunPayment payment, NpcContribution record, ref bool authorized);
        partial void BindAuthorizedNpcOperation(NpcContributionBinding binding, ref bool authorized);
        partial void ResetNpcTransactions();

        private void ResetNpcContributions()
        {
            ResetNpcTransactions();
            npcContributions.Clear();
            npcContributionRoutines.Clear();
            npcJournalRetry.Reset();
            npcHostJournalClock.InvalidateSnapshot();
        }
    }
}
