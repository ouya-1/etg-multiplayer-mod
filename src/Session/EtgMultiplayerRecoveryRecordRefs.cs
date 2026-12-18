using System;
using System.Collections.Generic;
using System.IO;
using RecoveryPickupRefs = EtgMultiplayer.EtgMultiplayerPlugin.RecoveryPickupRefs;

namespace EtgMultiplayer
{
    internal static class RecoveryRecordRefs
    {
        // Null means a legacy record has no suffix; an explicit empty suffix is valid.
        internal static string ReadEquipmentSuffix(BinaryReader reader, RecoveryPickupRefs refs)
        {
            if (refs.Stamped || reader.BaseStream.Position < reader.BaseStream.Length)
                return refs.ReadText(reader.ReadString());
            return null;
        }

        // Vitals carry only the text; a stats record also carries its ordered card IDs.
        internal static void ReadEquipment(ref string text, RecoveryPickupRefs refs, List<int> cardItems = null)
        {
            if (cardItems != null)
                for (int i = 0; i < cardItems.Count; ++i) cardItems[i] = refs.ReadCardId(cardItems[i]);
            text = refs.ReadText(text);
        }

        internal static string ProjectStatsEquipment(string text, RecoveryPickupRefs refs, out Func<int, int> storeCardId)
        {
            string equipment = refs.WriteText(text);
            storeCardId = refs.StoreCardId;
            return equipment;
        }
    }
}
