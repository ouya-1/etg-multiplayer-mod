using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    internal sealed class EtgMultiplayerStatsEquipmentPageCore
    {
        private readonly Dictionary<Guid, int> statsEquipmentPages = new Dictionary<Guid, int>();
        private readonly Dictionary<int, int> settlementEquipmentPages = new Dictionary<int, int>();
        private Guid equipmentSettlement;

        // Switch partitions even when encoding fails and there is no page to commit.
        internal int BeginPage(Guid participantId, int slot, Guid settlement)
        {
            int page;
            if (settlement == Guid.Empty) statsEquipmentPages.TryGetValue(participantId, out page);
            else
            {
                if (equipmentSettlement != settlement)
                {
                    equipmentSettlement = settlement;
                    settlementEquipmentPages.Clear();
                }
                settlementEquipmentPages.TryGetValue(slot, out page);
            }
            return page;
        }

        internal void CommitPage(Guid participantId, int slot, Guid settlement, int page)
        {
            if (settlement == Guid.Empty) statsEquipmentPages[participantId] = page;
            else settlementEquipmentPages[slot] = page;
        }

        // Session cleanup discards cursors, not the settlement partition key.
        internal void ResetPages()
        {
            statsEquipmentPages.Clear();
            settlementEquipmentPages.Clear();
        }
    }
}
