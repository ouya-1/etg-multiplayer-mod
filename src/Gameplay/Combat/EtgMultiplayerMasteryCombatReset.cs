namespace EtgMultiplayer
{
    using System.Collections.Generic;

    internal static class MasteryCombatReset
    {
        internal static void ClearBlinkIterators(HashSet<object> ownedClientBlinkIterators)
        {
            ownedClientBlinkIterators.Clear();
        }

        internal static void ClearMagazineRacks(MagazineRackReplayFloorCore magazineRackReplay)
        {
            magazineRackReplay.Reset();
        }
    }
}
