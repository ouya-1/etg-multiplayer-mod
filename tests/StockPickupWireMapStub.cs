#if INSTALLED_PICKUP_FIXTURE
// Only the native database is modeled. Lookup and wire ordering come from the product map.
internal static class InstalledPickupFixture
{
    internal static EtgMultiplayer.CompatPickupWireMap Build(params PickupObject[] items)
    {
        var slots = new System.Collections.Generic.List<PickupObject>(new PickupObject[824]);
        foreach (PickupObject item in items) slots[item.PickupObjectId] = item;
        return EtgMultiplayer.CompatPickupWireMap.Build(slots, new EtgMultiplayer.CompatPickupCatalog());
    }
}
public class CurrencyPickup : PickupObject { public bool IsMetaCurrency; }
#if VITALS_STOCK
public class PickupObject { public int PickupObjectId; }
public class Gun : PickupObject { }
public class PlayerItem : PickupObject { }
public class PassiveItem : PickupObject { }
public static class PickupObjectDatabase
{
    internal static readonly System.Collections.Generic.Dictionary<int, PickupObject> Items = new System.Collections.Generic.Dictionary<int, PickupObject>();
    public static PickupObject GetById(int id) { PickupObject item; return Items.TryGetValue(id, out item) ? item : null; }
}
#endif
#else
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // These offline fixtures have no external pickups. Stock Hello and assignment
        // carry no catalog trailer, so neither stamp is sent or compared.
        private sealed class StockPickupWireMap
        {
            internal readonly bool HasExternal = false;
            internal readonly ulong CatalogStamp = 0, LayoutStamp = 0;
        }

        private readonly StockPickupWireMap pickupWireMap = new StockPickupWireMap();
    }
}
#endif
