using System;

namespace EtgMultiplayer
{
    // #300 P0-W1 only: wire serialization A/B switch for the player-shot path.
    // Default mask 0 = new path; an explicit ETGM_ALLOC_A1_LEGACY bit16 selects the old path.
    // W2-W5 are intentionally not present in this commit.
    internal static class AllocA1Pilot
    {
        internal const int PlayerShotWireBit = 1 << 4; // 16

        private static readonly int legacyMask = ReadLegacyMask();

        internal static bool Legacy(int bit)
        {
            return (legacyMask & bit) != 0;
        }

        // Unset/empty/non-numeric/negative/parse failure means 0 (new path); never log the env value.
        private static int ReadLegacyMask()
        {
            try
            {
                string text = Environment.GetEnvironmentVariable("ETGM_ALLOC_A1_LEGACY");
                int value;
                if (!string.IsNullOrEmpty(text) && int.TryParse(text, out value) && value >= 0)
                    return value;
            }
            catch (Exception)
            {
            }
            return 0;
        }
    }
}
