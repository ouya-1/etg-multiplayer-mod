namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void ClearMasteryItemCredits()
        {
            ClearMasteryTemplates();
            localMasteryCreditedFloors.Clear();
            localForgeClearCreditedFloors.Clear();
        }
    }
}
