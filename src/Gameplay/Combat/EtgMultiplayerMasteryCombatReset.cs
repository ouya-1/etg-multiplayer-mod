namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void ClearMasteryBlinkIterators()
        {
            ownedClientBlinkIterators.Clear();
        }

        private void ClearMasteryMagazineRacks()
        {
            magazineRackReplay.Reset();
        }
    }
}
