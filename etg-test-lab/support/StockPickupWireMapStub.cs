namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Admission fixtures model one stock directory; the product writes and checks its trailer.
        private sealed class StockPickupWireMap
        {
            internal readonly bool HasExternal = false;
            internal readonly ulong CatalogStamp = 0x12345678, LayoutStamp = 0x89abcdef;
        }

        private static readonly StockPickupWireMap pickupWireMap = new StockPickupWireMap();

        private static byte[] StockHelloPacket(int headerBytes)
        {
            byte[] packet = new byte[headerBytes + CompatCatalogHello.TrailerBytes];
            CompatCatalogHello.Write(packet, headerBytes, pickupWireMap.CatalogStamp, pickupWireMap.LayoutStamp);
            return packet;
        }
    }
}
