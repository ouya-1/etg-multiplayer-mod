namespace EtgMultiplayer
{
    // Tokens run from 1 through 0x00FFFFFE. Neither a tie nor a half turn orders the pair.
    internal static class CoinAnnounceRingRules
    {
        private const uint CoinTokenRingMod = 0x00FFFFFEu; // PersonalCoinRules.SequenceMask - 1u
        private const uint CoinTokenRingHalf = CoinTokenRingMod >> 1;             // 0x007FFFFF

        internal static bool IsValidCoinToken(uint token)
        {
            return token >= 1u && token <= CoinTokenRingMod;
        }

        internal static bool IsCoinTokenBefore(uint a, uint b)
        {
            if (a == b) return false;
            uint ua = a - 1u;
            uint ub = b - 1u;
            uint delta = ub >= ua ? (ub - ua) : (CoinTokenRingMod - ua + ub);
            return delta > 0u && delta < CoinTokenRingHalf;
        }
    }
}
