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
            localMagazineRackIds.Clear();
            replayedMagazineRackFloor = int.MinValue;
            replayedMagazineRackIds.Clear();
        }
    }
}
