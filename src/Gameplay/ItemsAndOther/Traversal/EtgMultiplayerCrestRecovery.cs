using System;
using System.Collections.Generic;
using System.IO;

namespace EtgMultiplayer
{
    internal static class CrestRecoveryJournal
    {
        internal static void Validate<T>(Dictionary<Guid, int> items, List<CrestOfferingFrame> transactions,
            List<T> passives, Func<T, int> pickupId, Guid owner, uint epoch, int floor)
        {
            foreach (var item in items)
                if (item.Value >= passives.Count || pickupId(passives[item.Value]) != 305)
                    throw new InvalidDataException("Crest token does not belong to the saved inventory.");
            foreach (CrestOfferingFrame frame in transactions)
                if (!frame.offerings.ContainsKey(owner) || (epoch != 0 && frame.epoch != epoch)
                    || (floor != 0 && frame.floor > floor))
                    throw new InvalidDataException("Crest transaction does not belong to the saved owner or world.");
        }

        internal static void WriteEntries(BinaryWriter writer, Dictionary<Guid, int> items, List<CrestOfferingFrame> transactions)
        {
            writer.Write(items.Count);
            foreach (var item in items)
            {
                writer.Write(item.Key.ToByteArray());
                writer.Write(item.Value);
            }
            writer.Write(transactions.Count);
            foreach (var transaction in transactions)
            {
                byte[] packet = CrestOfferingWire.Build(transaction);
                writer.Write(packet.Length);
                writer.Write(packet);
            }
        }

        // A record from before the crest suffix ends exactly here, with no presence byte.
        internal static bool ReadPresence(BinaryReader reader)
        {
            if (reader.BaseStream.Position == reader.BaseStream.Length) return false;
            byte present = reader.ReadByte();
            if (present > 1) throw new InvalidDataException("Invalid crest journal presence.");
            return present != 0;
        }

        internal static void ReadEntries(BinaryReader reader, Dictionary<Guid, int> items, List<CrestOfferingFrame> transactions)
        {
            int count = reader.ReadInt32();
            if (count < 0 || count > 256) throw new InvalidDataException("Invalid crest inventory count.");
            var indices = new HashSet<int>();
            for (int index = 0; index < count; index++)
            {
                Guid token = new Guid(reader.ReadBytes(16));
                int inventoryIndex = reader.ReadInt32();
                if (token == Guid.Empty || items.ContainsKey(token) || inventoryIndex < 0
                    || inventoryIndex >= 256 || !indices.Add(inventoryIndex))
                    throw new InvalidDataException("Invalid crest inventory token.");
                items.Add(token, inventoryIndex);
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
                transactions.Add(frame);
            }
        }
    }
}
