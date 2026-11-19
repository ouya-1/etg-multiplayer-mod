using System;
using System.Collections.Generic;
using System.IO;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class CrestRecoverySnapshot
        {
            public readonly Dictionary<Guid, int> items = new Dictionary<Guid, int>();
            public readonly List<CrestOfferingFrame> transactions = new List<CrestOfferingFrame>();
        }

        private RecoveryInventory CaptureCrestRecoveryInventory(PlayerController player, out CrestRecoverySnapshot snapshot)
        {
            snapshot = CaptureCrestRecovery(player);
            var passives = new List<PassiveItem>(player.passiveItems);
            RecoveryInventory inventory = CaptureRecoveryInventory(player);
            foreach (var item in snapshot.items)
                RequireRecovery(item.Value < player.passiveItems.Count
                    && ReferenceEquals(passives[item.Value], player.passiveItems[item.Value]),
                    "Crest inventory changed during snapshot capture.");
            return inventory;
        }

        private static void ValidateCrestRecovery(CrestRecoverySnapshot snapshot, RecoveryInventory inventory,
            Guid owner, uint epoch, int floor)
        {
            if (snapshot == null) return;
            foreach (var item in snapshot.items)
                RequireRecovery(item.Value < inventory.passives.Count
                    && inventory.passives[item.Value].state.pickupId == 305,
                    "Crest token does not belong to the saved inventory.");
            foreach (CrestOfferingFrame frame in snapshot.transactions)
                RequireRecovery(frame.offerings.ContainsKey(owner)
                    && (epoch == 0 || frame.epoch == epoch) && (floor == 0 || frame.floor <= floor),
                    "Crest transaction does not belong to the saved owner or world.");
        }

        private CrestRecoverySnapshot CaptureCrestRecovery(PlayerController player)
        {
            var snapshot = new CrestRecoverySnapshot();
            for (int index = 0; index < player.passiveItems.Count; index++)
            {
                PassiveItem item = player.passiveItems[index];
                if (item is CathedralCrestItem) snapshot.items.Add(CrestItemToken(item), index);
            }
            foreach (var transaction in crestOfferings.Values)
                if (!transaction.cancelled && (transaction.committed
                    || transaction.frame.offerings.ContainsKey(participantId)))
                    snapshot.transactions.Add(CrestOfferingWire.Copy(transaction.frame,
                        transaction.committed ? CrestOfferingCommand.Commit : CrestOfferingCommand.Prepare));
            return snapshot;
        }

        private static void WriteCrestRecovery(BinaryWriter writer, CrestRecoverySnapshot snapshot)
        {
            writer.Write(snapshot != null);
            if (snapshot == null) return;
            writer.Write(snapshot.items.Count);
            foreach (var item in snapshot.items)
            {
                writer.Write(item.Key.ToByteArray());
                writer.Write(item.Value);
            }
            writer.Write(snapshot.transactions.Count);
            foreach (var transaction in snapshot.transactions)
            {
                byte[] packet = CrestOfferingWire.Build(transaction);
                writer.Write(packet.Length);
                writer.Write(packet);
            }
        }

        private static CrestRecoverySnapshot ReadCrestRecovery(BinaryReader reader)
        {
            if (reader.BaseStream.Position == reader.BaseStream.Length) return null;
            byte present = reader.ReadByte();
            if (present > 1) throw new InvalidDataException("Invalid crest journal presence.");
            if (present == 0) return null;
            var snapshot = new CrestRecoverySnapshot();
            int count = reader.ReadInt32();
            if (count < 0 || count > 256) throw new InvalidDataException("Invalid crest inventory count.");
            var indices = new HashSet<int>();
            for (int index = 0; index < count; index++)
            {
                Guid token = new Guid(reader.ReadBytes(16));
                int inventoryIndex = reader.ReadInt32();
                if (token == Guid.Empty || snapshot.items.ContainsKey(token) || inventoryIndex < 0
                    || inventoryIndex >= 256 || !indices.Add(inventoryIndex))
                    throw new InvalidDataException("Invalid crest inventory token.");
                snapshot.items.Add(token, inventoryIndex);
            }
            count = reader.ReadInt32();
            if (count < 0 || count > 4096) throw new InvalidDataException("Invalid crest transaction count.");
            var operations = new HashSet<Guid>();
            for (int index = 0; index < count; index++)
            {
                int size = reader.ReadInt32();
                if (size < CrestOfferingWire.Header || size > CrestOfferingWire.Header + 128)
                    throw new InvalidDataException("Invalid crest transaction size.");
                CrestOfferingFrame frame;
                if (!CrestOfferingWire.TryRead(reader.ReadBytes(size), out frame)
                    || (frame.command != CrestOfferingCommand.Prepare && frame.command != CrestOfferingCommand.Commit)
                    || !operations.Add(frame.operation)) throw new InvalidDataException("Invalid crest transaction.");
                snapshot.transactions.Add(frame);
            }
            return snapshot;
        }

        private void RestoreCrestTransactions(CrestRecoverySnapshot snapshot)
        {
            if (snapshot == null) return;
            if (crestOfferingEpoch != 0 && crestOfferingEpoch != sessionEpoch) crestOfferings.Clear();
            crestOfferingEpoch = sessionEpoch;
            foreach (CrestOfferingFrame saved in snapshot.transactions)
            {
                CrestOfferingTransaction transaction;
                crestOfferings.TryGetValue(saved.operation, out transaction);
                if (transaction != null && transaction.committed) continue;
                var frame = CrestOfferingWire.Copy(saved, saved.command);
                frame.epoch = sessionEpoch;
                if (transaction == null)
                {
                    transaction = new CrestOfferingTransaction();
                    crestOfferings.Add(frame.operation, transaction);
                }
                transaction.frame = frame;
                transaction.committed = frame.command == CrestOfferingCommand.Commit;
                transaction.cancelled = false;
                transaction.pendingRequest = false;
                transaction.prepared = frame.offerings.ContainsKey(participantId);
                transaction.expiresAt = 0f;
                transaction.retryAt = 0f;
                if (!IsClient && !transaction.committed) transaction.cancelled = true;
            }
        }

        private void RestoreCrestRecovery(CrestRecoverySnapshot snapshot, PlayerController player)
        {
            var bindings = new Dictionary<Guid, PassiveItem>();
            if (snapshot != null)
                foreach (var item in snapshot.items)
                {
                    if (item.Value >= player.passiveItems.Count || !(player.passiveItems[item.Value] is CathedralCrestItem))
                        throw new InvalidDataException("Crest token does not belong to the restored inventory.");
                    bindings.Add(item.Key, player.passiveItems[item.Value]);
                }
            if (crestOfferingEpoch != 0 && crestOfferingEpoch != sessionEpoch) crestOfferings.Clear();
            crestOfferingEpoch = sessionEpoch;
            crestOfferingItems = bindings;
            RestoreCrestTransactions(snapshot);
            foreach (var transaction in crestOfferings.Values)
            {
                transaction.localApplied = false;
                transaction.localPersisted = false;
                transaction.retryAt = 0f;
            }
        }

        private void RetainMountedCrestBindings(PlayerController player)
        {
            foreach (var item in new List<KeyValuePair<Guid, PassiveItem>>(crestOfferingItems))
                if (item.Value == null || !player.passiveItems.Contains(item.Value)) crestOfferingItems.Remove(item.Key);
        }
    }
}
