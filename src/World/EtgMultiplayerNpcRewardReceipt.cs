using System;
using System.Collections.Generic;
using System.IO;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private enum NpcRewardEvidence : byte { None, Observed, Returned, Uncertain }

        partial void CompleteNpcContributionReward(NpcRewardOrigin origin, DebrisObject result, Exception failure)
        {
            if (origin.operation == Guid.Empty) return;
            List<NpcContribution> records = new List<NpcContribution>();
            foreach (NpcContribution record in npcContributions)
                if (record.operation == origin.operation) records.Add(record);
            if (records.Count == 0) return;
            try
            {
                if (failure != null || result == null || !ReferenceEquals(origin.debris, result)
                    || origin.pickup == null || !(origin.pickup is Gun))
                    throw new InvalidOperationException("NPC native reward did not return its observed gun debris.");
                bool found = false;
                foreach (PickupObject child in result.GetComponentsInChildren<PickupObject>(true))
                    if (ReferenceEquals(child, origin.pickup)) found = true;
                if (!found) throw new InvalidOperationException("NPC returned debris does not contain the observed reward.");
                foreach (NpcContribution record in records)
                    if (record.rewardEvidence != NpcRewardEvidence.Observed
                        || !ReferenceEquals(record.reward, origin.pickup) || record.rewardId != origin.pickup.PickupObjectId)
                        throw new InvalidOperationException("NPC native reward conflicts with its first observation.");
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
                    record.rewardEvidence = NpcRewardEvidence.Returned;
                }
                CaptureAuthorizedNpcResult(origin, equipment);
            }
            catch (Exception e)
            {
                // This is evidence, not an instruction to retry, refund, or grant the item.
                foreach (NpcContribution record in records) record.rewardEvidence = NpcRewardEvidence.Uncertain;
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
                if (record.operation == operation) record.rewardEvidence = NpcRewardEvidence.Uncertain;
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
            RequireRecovery((byte)record.rewardEvidence <= (byte)NpcRewardEvidence.Uncertain,
                "Invalid NPC reward evidence.");
            bool hasEquipment = record.rewardEquipment != null;
            RequireRecovery(record.rewardEvidence != NpcRewardEvidence.None
                || (record.rewardId == -1 && record.requestedId == -1 && !hasEquipment), "Unexpected NPC reward observation.");
            RequireRecovery(record.rewardEvidence == NpcRewardEvidence.None || record.operation != Guid.Empty,
                "NPC reward evidence has no operation.");
            RequireRecovery(record.rewardEvidence != NpcRewardEvidence.Observed || (record.rewardId >= 0 && !hasEquipment),
                "Invalid observed NPC reward.");
            RequireRecovery(record.rewardEvidence != NpcRewardEvidence.Returned || (record.rewardId >= 0 && hasEquipment),
                "Missing returned NPC reward equipment.");
            RequireRecovery(!hasEquipment || (record.rewardEquipment.state != null
                && record.rewardEquipment.state.pickupId == record.rewardId), "NPC reward equipment identity mismatch.");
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
                RequireRecovery(first.participant == record.participant && first.service == record.service
                    && first.originEpoch == record.originEpoch && first.floor == record.floor
                    && first.requestedId == record.requestedId && first.rewardId == record.rewardId
                    && first.rewardEvidence == record.rewardEvidence
                    && ((first.rewardEquipment == null && record.rewardEquipment == null)
                        || (first.rewardEquipment != null && record.rewardEquipment != null
                            && SameNpcEquipment(first.rewardEquipment, record.rewardEquipment))),
                    "NPC operation has inconsistent reward evidence.");
            }
        }
    }
}
