namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Only transport is in memory. The sender creates the pages and the receiver assembles them.
        // A test can substitute a damaged final table without changing the equipment it belongs to.
        private void DeliverSettlement(EtgMultiplayerPlugin receiver, byte[] replacementTable = null)
        {
#if SETTLEMENT_EQUIPMENT_PAGES
            SendSettlementWithEquipment(packet => {
                if (packet[4] == MsgRunStats) receiver.HandleStatsEquipment(packet);
                else if (packet[4] == MsgSettlement) receiver.HandleSettlement(replacementTable ?? packet);
                else throw new System.InvalidOperationException("Unexpected settlement message");
            });
#else
            receiver.HandleSettlement(replacementTable ?? finalSettlementPacket);
#endif
        }
    }
}
