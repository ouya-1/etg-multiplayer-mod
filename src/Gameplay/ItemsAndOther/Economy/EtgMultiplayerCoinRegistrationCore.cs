namespace EtgMultiplayer
{
    // Registration statistics and the id sequence outlive floor and ledger resets.
    internal sealed class CoinRegistrationCore
    {
        private uint nextCoinId = 1u;
        private long coinSourceMisses;
        private long metaCoinsRegistered;
        private long personalCoinsRegistered;

        internal uint NextCoinId { get { return nextCoinId; } }
        internal long SourceMisses { get { return coinSourceMisses; } }
        internal long MetaRegistered { get { return metaCoinsRegistered; } }
        internal long PersonalRegistered { get { return personalCoinsRegistered; } }

        // Attempts count even if the terminal ledger subsequently refuses the coin.
        internal void RecordMetaRegistration() { metaCoinsRegistered++; }
        internal void RecordPersonalRegistration() { personalCoinsRegistered++; }

        // Includes replica failures and recoverable capacity deferrals.
        internal void RecordSourceMiss() { coinSourceMisses++; }

        internal bool TryRegisterGrounded(CoinTerminalLedger terminals, uint coinId)
        {
            if (!terminals.MarkGrounded(coinId, 0u)) return false;
            // Both admission paths treat zero as exhausted, never as a fresh sequence.
            unchecked { nextCoinId++; }
            return true;
        }
    }
}
