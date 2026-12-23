using System;
using System.Collections.Generic;
using System.IO;

namespace EtgMultiplayer
{
    internal static class NpcHostJournalPolicy
    {
        internal const byte RecoveryKind = 4;
        internal const ushort Format = 2;

        internal static bool Valid(Guid host, Guid branch, uint epoch, int floor)
        {
            return host != Guid.Empty && branch != Guid.Empty && epoch != 0 && floor > 0 && floor <= ushort.MaxValue;
        }

        internal static bool IsSuccessor(Guid host, Guid branch, uint epoch, int floor,
            Guid nextHost, Guid nextBranch, uint nextEpoch, int nextFloor)
        {
            return host == nextHost && branch == nextBranch && epoch == nextEpoch && floor <= nextFloor;
        }

        internal static bool SameGeneration(int captured, int current) { return captured == current; }

        internal static bool RetainsEvidence(NpcRewardEvidence old, NpcRewardEvidence current,
            bool wasPrepared, bool nowPrepared)
        {
            return (old == NpcRewardEvidence.None || current != NpcRewardEvidence.None)
                && (old != NpcRewardEvidence.Uncertain || current == NpcRewardEvidence.Uncertain)
                && (old != NpcRewardEvidence.Returned || current == NpcRewardEvidence.Returned || current == NpcRewardEvidence.Uncertain)
                && (wasPrepared || !nowPrepared);
        }

        internal static bool SamePayload(byte[] first, byte[] second)
        {
            if (first == null || second == null || first.Length != second.Length) return false;
            for (int i = 0; i < first.Length; i++) if (first[i] != second[i]) return false;
            return true;
        }

        internal static void ValidateCommitments(List<CrestOfferingFrame> previous, List<CrestOfferingFrame> next)
        {
            foreach (CrestOfferingFrame old in previous)
            {
                if (old.command != CrestOfferingCommand.Commit) continue;
                CrestOfferingFrame current = next == null ? null
                    : next.Find(value => value.operation == old.operation);
                RequireRecovery(current != null && current.command == CrestOfferingCommand.Commit
                    && current.requester == old.requester && current.token == old.token
                    && current.floor == old.floor && current.door == old.door
                    && current.offerings.Count == old.offerings.Count,
                    "NPC host journal would lose a committed crest offering; preserved.");
                foreach (var offering in old.offerings)
                {
                    Guid token;
                    RequireRecovery(current.offerings.TryGetValue(offering.Key, out token) && token == offering.Value,
                        "NPC host journal would change a committed crest owner token; preserved.");
                }
            }
        }

        private static void RequireRecovery(bool ok, string message)
        {
            if (!ok) throw new InvalidDataException(message);
        }
    }
}
