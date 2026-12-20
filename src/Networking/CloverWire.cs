namespace EtgMultiplayer
{
    internal static class CloverWire
    {
        internal const byte Message = 0x5C;
        internal const byte CloverHoldingFlag = 1;
        internal const byte ChestFriendshipHoldingFlag = 2;
        internal const byte BankBagHoldingFlag = 4;
        internal const byte HoldingMask = CloverHoldingFlag | ChestFriendshipHoldingFlag | BankBagHoldingFlag;
    }
}
