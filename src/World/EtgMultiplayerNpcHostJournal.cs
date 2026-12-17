using System;
using System.Collections.Generic;
using System.IO;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte RecoveryKindNpcHost = 4;
        private const ushort NpcHostJournalFormat = 2;
        private bool npcHostJournalWriting;
        private readonly EtgMultiplayerNpcJournalRetryCore npcJournalRetry = new EtgMultiplayerNpcJournalRetryCore();
        private readonly HostNpcJournalGenerationCore npcHostJournalClock = new HostNpcJournalGenerationCore();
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
                if (generation != npcHostJournalGeneration) return false;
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
            if (first == null || second == null || first.Length != second.Length) return false;
            for (int i = 0; i < first.Length; i++) if (first[i] != second[i]) return false;
            return true;
        }

        private static void ValidateNpcHostJournal(NpcHostJournal journal)
        {
            RequireRecovery(journal != null && journal.host != Guid.Empty && journal.branch != Guid.Empty
                && journal.epoch != 0 && journal.floor > 0 && journal.floor <= ushort.MaxValue,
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
            RequireRecovery(previous.host == next.host && previous.branch == next.branch
                && previous.epoch == next.epoch && previous.floor <= next.floor,
                "NPC host journal identity or floor regressed; preserved.");
            NpcTradeCodec.ValidateSuccessor(NpcTradeCodec.DecodeOptional(previous.transactions),
                NpcTradeCodec.DecodeOptional(next.transactions));
            if (previous.crest != null)
                foreach (CrestOfferingFrame old in previous.crest.transactions)
                {
                    if (old.command != CrestOfferingCommand.Commit) continue;
                    CrestOfferingFrame current = next.crest == null ? null
                        : next.crest.transactions.Find(value => value.operation == old.operation);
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
                    && (old.rewardEvidence == NpcRewardEvidence.None || current.rewardEvidence != NpcRewardEvidence.None)
                    && (old.rewardEvidence != NpcRewardEvidence.Uncertain || current.rewardEvidence == NpcRewardEvidence.Uncertain)
                    && (old.rewardEvidence != NpcRewardEvidence.Returned
                        || current.rewardEvidence == NpcRewardEvidence.Returned || current.rewardEvidence == NpcRewardEvidence.Uncertain)
                    && (old.debit == NpcDebitEvidence.Prepared || current.debit != NpcDebitEvidence.Prepared),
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
    }
}
