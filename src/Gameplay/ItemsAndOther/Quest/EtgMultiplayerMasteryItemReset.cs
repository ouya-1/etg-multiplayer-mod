namespace EtgMultiplayer
{
    using System.Collections.Generic;

    internal sealed class MasteryItemCreditLedger
    {
        private readonly HashSet<int> localMasteryCreditedFloors = new HashSet<int>();
        private readonly HashSet<int> localForgeClearCreditedFloors = new HashSet<int>();

        internal bool TryCreditMastery(int floor)
        {
            return localMasteryCreditedFloors.Add(floor);
        }

        internal bool HasForgeCredit(int floor)
        {
            return localForgeClearCreditedFloors.Contains(floor);
        }

        internal void RecordForgeCredit(int floor)
        {
            localForgeClearCreditedFloors.Add(floor);
        }

        internal void Reset()
        {
            localMasteryCreditedFloors.Clear();
            localForgeClearCreditedFloors.Clear();
        }
    }
}
