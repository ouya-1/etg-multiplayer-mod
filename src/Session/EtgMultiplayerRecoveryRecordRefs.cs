using System.IO;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static PlayerVitals ReadRecoveryVitalsRecord(byte[] bytes, int offset, RecoveryPickupRefs refs)
        {
            PlayerVitals row = ReadVitalsRecord(bytes, offset);
            if (row != null) row.equipText = refs.ReadText(row.equipText);
            return row;
        }

        private static string ReadRecoveryEquipmentText(BinaryReader reader, RecoveryInventory inventory, RecoveryPickupRefs refs)
        {
            if (refs.Stamped || reader.BaseStream.Position < reader.BaseStream.Length)
                return refs.ReadText(reader.ReadString());
            // The inventory has already been localized; old files predating this suffix use it directly.
            return CardItemsText(RecoveryInventoryItems(inventory));
        }

        private string WriteRecoveryStatsRecord(byte[] bytes, int offset, int slot, PlayerRunStats stats, RecoveryPickupRefs refs)
        {
            string equipment = refs.WriteText(stats.cardItemsText);
            WriteRunStatsRecord(bytes, offset, slot, stats, false, equipment, refs.StoreCardId);
            return equipment;
        }

        private static PlayerRunStats ReadRecoveryStatsRecord(byte[] bytes, int offset, RecoveryPickupRefs refs)
        {
            PlayerRunStats row = ReadRunStatsRecord(bytes, offset);
            if (row != null)
            {
                for (int i = 0; i < row.cardItems.Count; ++i) row.cardItems[i] = refs.ReadCardId(row.cardItems[i]);
                row.cardItemsText = refs.ReadText(row.cardItemsText);
            }
            return row;
        }
    }
}
