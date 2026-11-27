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
