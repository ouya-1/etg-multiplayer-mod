using System;

namespace EtgMultiplayer
{
    internal enum NpcRewardEvidence : byte { None = 0, Observed = 1, Returned = 2, Uncertain = 3 }

    internal static class NpcRewardReceiptPolicy
    {
        internal static void RequireReturnedDebris(DebrisObject observed, DebrisObject result,
            PickupObject pickup, Exception failure)
        {
            if (failure != null || result == null || !ReferenceEquals(observed, result)
                || pickup == null || !(pickup is Gun))
                throw new InvalidOperationException("NPC native reward did not return its observed gun debris.");
            bool found = false;
            foreach (PickupObject child in result.GetComponentsInChildren<PickupObject>(true))
                if (ReferenceEquals(child, pickup)) found = true;
            if (!found) throw new InvalidOperationException("NPC returned debris does not contain the observed reward.");
        }

        internal static void RequireObservation(NpcRewardEvidence evidence, PickupObject observed,
            PickupObject returned, int rewardId)
        {
            if (evidence != NpcRewardEvidence.Observed || !ReferenceEquals(observed, returned)
                || rewardId != returned.PickupObjectId)
                throw new InvalidOperationException("NPC native reward conflicts with its first observation.");
        }

        internal enum Observation { Skip, Record, Conflict }

        internal static Observation Observe(int previousId, PickupObject previous, PickupObject pickup, NpcRewardEvidence evidence)
        {
            if (previousId >= 0) return ReferenceEquals(previous, pickup) ? Observation.Skip : Observation.Conflict;
            return evidence == NpcRewardEvidence.Uncertain ? Observation.Skip : Observation.Record;
        }

        internal static NpcRewardEvidence Completion(bool confirmed)
        {
            return confirmed ? NpcRewardEvidence.Returned : NpcRewardEvidence.Uncertain;
        }

        internal static string SerializationError(NpcRewardEvidence evidence, int rewardId, int requestedId,
            Guid operation, bool hasEquipment, bool equipmentMatches)
        {
            if ((byte)evidence > (byte)NpcRewardEvidence.Uncertain) return "Invalid NPC reward evidence.";
            if (evidence == NpcRewardEvidence.None && (rewardId != -1 || requestedId != -1 || hasEquipment))
                return "Unexpected NPC reward observation.";
            if (evidence != NpcRewardEvidence.None && operation == Guid.Empty) return "NPC reward evidence has no operation.";
            if (evidence == NpcRewardEvidence.Observed && (rewardId < 0 || hasEquipment)) return "Invalid observed NPC reward.";
            if (evidence == NpcRewardEvidence.Returned && (rewardId < 0 || !hasEquipment)) return "Missing returned NPC reward equipment.";
            if (hasEquipment && !equipmentMatches) return "NPC reward equipment identity mismatch.";
            return null;
        }

        internal struct Operation
        {
            internal Guid participant;
            internal byte service;
            internal uint originEpoch;
            internal int floor, requestedId, rewardId;
            internal NpcRewardEvidence evidence;
        }

        internal static bool Consistent(Operation a, Operation b, bool firstHasEquipment, bool currentHasEquipment)
        {
            return a.participant == b.participant && a.service == b.service && a.originEpoch == b.originEpoch
                && a.floor == b.floor && a.requestedId == b.requestedId && a.rewardId == b.rewardId
                && a.evidence == b.evidence && firstHasEquipment == currentHasEquipment;
        }
    }
}
