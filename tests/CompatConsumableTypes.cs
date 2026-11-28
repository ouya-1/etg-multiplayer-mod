// For offline directories that do not otherwise model any consumable prefab.
public class HealthPickup : PickupObject { }
public class AmmoPickup : PickupObject { }
public class KeyBulletPickup : PickupObject { }
public class SilencerItem : PickupObject { }
public class NPCCellKeyItem : PickupObject { }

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
#endif
