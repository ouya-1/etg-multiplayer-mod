namespace EtgMultiplayer
{
    internal static class PickupWire
    {
        internal const byte Drop = 0x50;
        internal const byte Spawn = 0x51;
        internal const byte Claim = 0x52;
        internal const byte Remove = 0x53;
        internal const byte Ack = 0x55;
        internal const byte DropAck = 0x56;
        internal const byte Reject = 0x57;
        internal const byte Share = 0x58;
        internal const byte ShareResult = 0x59;
        internal const byte Retract = 0x5A;

        internal const int HeaderSize = 40;
        internal const int StateMinimum = 31;
        internal const int SpawnLength = HeaderSize + StateMinimum;
        internal const int MaxPickupStateBytes = 900;
    }
}
