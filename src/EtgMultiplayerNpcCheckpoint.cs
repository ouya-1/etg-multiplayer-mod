using System;
using System.Collections.Generic;
using System.IO;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void ValidateNpcCheckpoint(CheckpointPlayer player, uint epoch, int destinationFloor)
        {
            RequireRecovery(player != null && epoch != 0 && destinationFloor > 0
                && destinationFloor <= ushort.MaxValue, "Invalid NPC checkpoint context.");
            ValidateNpcContributionInventory(player.npcContributions, player.identity, player.inventory);
            NpcTradeCodec.ValidateOwner(player.npcTransactions, player.identity, epoch, destinationFloor - 1);
            // The barrier captures the departing floor; its destination has not started yet.
            foreach (NpcContribution record in player.npcContributions)
                RequireRecovery(record.epoch == epoch && record.floor < destinationFloor,
                    "NPC contribution is outside the checkpoint snapshot.");
        }

        private static bool NpcCheckpointMatches(CheckpointPlayer player, Guid participant,
            byte slot, uint epoch, int destinationFloor)
        {
            if (player == null || player.identity != participant || player.slot != slot) return false;
            try { ValidateNpcCheckpoint(player, epoch, destinationFloor); return true; }
            catch (InvalidDataException) { return false; }
        }

        private static void RebaseNpcCheckpoint(HostCheckpoint checkpoint, uint epoch)
        {
            RequireRecovery(epoch != 0, "Invalid NPC continuation epoch.");
            // Validate and copy the complete roster before changing any record. Original IDs,
            // operations and origin epochs remain evidence, never authority in the new world.
            Dictionary<CheckpointPlayer, byte[]> trades = new Dictionary<CheckpointPlayer, byte[]>();
            List<NpcTrade> authority = NpcTradeCodec.DecodeOptional(checkpoint.npcTransactions);
            ValidateNpcTradeCheckpoint(checkpoint);
            Dictionary<CheckpointPlayer, List<NpcContribution>> copies =
                new Dictionary<CheckpointPlayer, List<NpcContribution>>();
            foreach (CheckpointPlayer player in checkpoint.players.Values)
            {
                ValidateNpcCheckpoint(player, checkpoint.epoch, checkpoint.floor.generation);
                List<NpcContribution> records = new List<NpcContribution>();
                foreach (NpcContribution source in player.npcContributions)
                {
                    NpcContribution copy = CopyNpcContribution(source);
                    copy.epoch = epoch;
                    records.Add(copy);
                }
                copies.Add(player, records);
                List<NpcTrade> local = NpcTradeCodec.DecodeOptional(player.npcTransactions);
                foreach (NpcTrade trade in local) trade.epoch = epoch;
                trades.Add(player, NpcTradeCodec.Encode(local));
            }
            foreach (NpcTrade trade in authority) trade.epoch = epoch;
            byte[] authorityBytes = NpcTradeCodec.Encode(authority);
            foreach (KeyValuePair<CheckpointPlayer, List<NpcContribution>> pair in copies)
            {
                pair.Key.npcContributions.Clear();
                pair.Key.npcContributions.AddRange(pair.Value);
                pair.Key.npcTransactions = trades[pair.Key];
                if (pair.Key.crest != null)
                    foreach (CrestOfferingFrame frame in pair.Key.crest.transactions) frame.epoch = epoch;
            }
            checkpoint.npcTransactions = authorityBytes;
        }

        private static bool HarmlessUnreservedNpcTrade(NpcTrade trade)
        {
            if (trade.result != null || trade.proposedResult != null || trade.claim != NpcTradeClaim.None) return false;
            foreach (NpcTradePayment payment in trade.payments)
                if (payment.local != NpcTradeLocalPayment.Waiting && payment.local != NpcTradeLocalPayment.Cancelled) return false;
            return true;
        }

        private static void ValidateNpcTradeCheckpoint(HostCheckpoint checkpoint)
        {
            RequireRecovery(checkpoint != null && checkpoint.floor != null, "Missing NPC checkpoint authority.");
            List<NpcTrade> authority = NpcTradeCodec.DecodeOptional(checkpoint.npcTransactions);
            foreach (NpcTrade trade in authority)
                RequireRecovery(trade.host == checkpoint.host && trade.branch == checkpoint.incomeBranch
                    && trade.epoch == checkpoint.epoch && trade.floor < checkpoint.floor.generation,
                    "NPC host authority is outside the coherent checkpoint.");
            foreach (CheckpointPlayer player in checkpoint.players.Values)
                foreach (NpcTrade local in NpcTradeCodec.DecodeOptional(player.npcTransactions))
                {
                    NpcTrade host = NpcTradeCodec.Find(authority, local.id);
                    RequireRecovery((host != null && NpcTradeCodec.SameIdentity(host, local)) || HarmlessUnreservedNpcTrade(local),
                        "NPC recipient checkpoint has no host reservation.");
                    if (host == null) continue;
                    foreach (NpcTradePayment payment in local.payments)
                    {
                        NpcTradePayment stored = host.Payment(payment.id);
                        if (stored == null && !payment.authorized
                            && (payment.local == NpcTradeLocalPayment.Waiting || payment.local == NpcTradeLocalPayment.Cancelled)) continue;
                        RequireRecovery(stored != null && stored.inventoryIndex == payment.inventoryIndex
                            && NpcTradeCodec.Same(stored.equipment, payment.equipment),
                            "NPC recipient checkpoint payment disagrees with the host.");
                    }
                    if (local.result != null)
                        RequireRecovery(host.pickupId == local.pickupId && NpcTradeCodec.Same(host.result, local.result),
                            "NPC recipient checkpoint result disagrees with the host.");
                    RequireRecovery(host.claim >= local.claim, "NPC recipient claim precedes its authority.");
                }
        }

        private void ValidateNpcCheckpointRestore(CheckpointPlayer player)
        {
            RequireRecovery(player.identity == participantId
                && player.slot == (IsClient ? mySlot : (byte)0), "NPC checkpoint restore has the wrong participant.");
            foreach (NpcContribution record in player.npcContributions)
                RequireRecovery(record.epoch == sessionEpoch, "NPC checkpoint restore has the wrong epoch.");
            ValidateNpcContributionInventory(player.npcContributions, player.identity, player.inventory);
        }

        private void RestoreNpcCheckpoint(CheckpointPlayer player)
        {
            ValidateNpcCheckpointRestore(player);
            RestoreNpcContributionRecords(player.npcContributions);
            RestoreNpcTradeCheckpoint(player);
        }

        partial void RestoreNpcTradeCheckpoint(CheckpointPlayer player);
    }
}
