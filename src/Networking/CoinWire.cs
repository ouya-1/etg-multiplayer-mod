namespace EtgMultiplayer
{
    internal static class CoinWire
    {
        internal const byte Spawn = 0x40;
        internal const byte Claim = 0x41;
        internal const byte Grant = 0x42;
        internal const byte Remove = 0x43;
        internal const byte GrantAck = 0x44;
        internal const byte Ledger = 0x45;
        internal const byte Announce = 0x46;
        internal const byte Adopt = 0x47;
        internal const byte Result = 0x4A;

        internal const int SpawnBodySize = 38;
        internal const int ClaimBodySize = 22;
        internal const int GrantBodySize = 65;
        internal const int RemoveBodySize = 15;
        internal const int GrantAckBodySize = 51;
        internal const int LedgerBodySize = 65;
        internal const int AnnounceBodySize = 38;
        internal const int AdoptBodySize = 22;
        internal const int ResultBodySize = 37;
    }
}
