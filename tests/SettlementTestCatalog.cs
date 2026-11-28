namespace EtgMultiplayer
{
    using System.Collections.Generic;
    using System.Globalization;

    // Only the installed game objects are synthetic. Both fixture peers use the product catalog and map.
    internal class PickupObject { public int PickupObjectId; }
    internal class Gun : PickupObject { }
    internal class PlayerItem : PickupObject { }
    internal class PassiveItem : PickupObject { }
    internal class CurrencyPickup : PickupObject { public bool IsMetaCurrency; }

    internal static class PickupObjectDatabase
    {
        private static readonly List<PickupObject> slots = new List<PickupObject>();
        internal static readonly CompatPickupWireMap Map;

        static PickupObjectDatabase()
        {
            var catalog = new CompatPickupCatalog();
            // Fill the preceding external slots so the 1000..1050 lists still span two pages.
            // Swap neighboring stable keys: a transmitted ID is not generally its local ID.
            for (int id = 0; id <= 1050; id++)
            {
                bool external = id >= CompatPickupWireMap.FirstExternal;
                slots.Add(id == 223 || id == 626 || external ? new PassiveItem { PickupObjectId = id } : null);
                if (external) catalog.Register("fixture:" + (id ^ 1).ToString("D4", CultureInfo.InvariantCulture), id);
            }
            Map = CompatPickupWireMap.Build(slots, catalog);
        }

        internal static PickupObject GetById(int id) { return id >= 0 && id < slots.Count ? slots[id] : null; }
    }

    public partial class EtgMultiplayerPlugin
    {
        private readonly CompatPickupWireMap pickupWireMap = PickupObjectDatabase.Map;
    }
}
