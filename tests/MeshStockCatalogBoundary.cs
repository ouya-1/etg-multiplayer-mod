namespace EtgMultiplayer
{
    internal class CompatPickupWireMap
    {
        internal readonly bool HasExternal = false;
        internal readonly ulong CatalogStamp = 0x12345678, LayoutStamp = 0x89abcdef;
        internal int ToWirePickupId(int id, bool gun) { return id; }
        internal int FromWirePickupId(int id, bool gun) { return id; }
        internal Gun ShadowGun(int id) { return PickupObjectDatabase.GetById(id) as Gun; }
    }
#if STOCK_CATALOG_HELLO
    public partial class EtgMultiplayerPlugin
    {
        private static readonly CompatPickupWireMap pickupWireMap = new CompatPickupWireMap();

        private static byte[] StockHelloPacket(int headerBytes)
        {
            byte[] packet = new byte[headerBytes + CompatCatalogHello.TrailerBytes];
            CompatCatalogHello.Write(packet, headerBytes, pickupWireMap.CatalogStamp, pickupWireMap.LayoutStamp);
            return packet;
        }
    }
#endif
}
