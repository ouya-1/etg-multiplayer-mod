namespace EtgMultiplayer
{
    internal static class SellWire
    {
        internal const byte Control = 0x64;
        internal const byte BeginAck = 1;
        internal const byte PitStage = 2;
        internal const byte PitAck = 3;
        internal const byte Pickup = 0x5D;
        internal const int PickupTailSize = 8;
    }
}
