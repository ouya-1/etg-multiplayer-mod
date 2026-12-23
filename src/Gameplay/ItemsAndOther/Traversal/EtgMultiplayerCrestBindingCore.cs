using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    internal sealed class EtgMultiplayerCrestBindingCore
    {
        private Dictionary<Guid, PassiveItem> crestOfferingItems = new Dictionary<Guid, PassiveItem>();
        private uint crestOfferingEpoch;

        internal bool HasEpochChanged(uint epoch)
        {
            return crestOfferingEpoch != 0 && crestOfferingEpoch != epoch;
        }

        internal void SetEpoch(uint epoch) { crestOfferingEpoch = epoch; }

        internal Guid GetOrCreateToken(PassiveItem item)
        {
            foreach (var known in crestOfferingItems)
                if (ReferenceEquals(known.Value, item)) return known.Key;
            Guid token = Guid.NewGuid();
            crestOfferingItems.Add(token, item);
            return token;
        }

        internal bool TryGetItem(Guid token, out PassiveItem item)
        {
            return crestOfferingItems.TryGetValue(token, out item);
        }

        // Take ownership of the restore table only after the entire inventory is validated.
        internal void ReplaceItems(Dictionary<Guid, PassiveItem> bindings)
        {
            crestOfferingItems = bindings;
        }

        internal void RetainMounted(PlayerController player)
        {
            foreach (var item in new List<KeyValuePair<Guid, PassiveItem>>(crestOfferingItems))
                if (item.Value == null || !player.passiveItems.Contains(item.Value)) crestOfferingItems.Remove(item.Key);
        }

        internal void ClearItems() { crestOfferingItems.Clear(); }
    }
}
