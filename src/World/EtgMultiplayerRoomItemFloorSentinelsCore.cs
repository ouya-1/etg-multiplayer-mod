namespace EtgMultiplayer
{
    internal sealed class RoomItemFloorSentinelsCore
    {
        private int remoteYellowChamberFloor = int.MinValue;
        private int clientAuraFloor = int.MinValue;

        internal bool EnterYellowChamberFloor(int hostFloorCounter)
        {
            if (remoteYellowChamberFloor == hostFloorCounter) return false;
            remoteYellowChamberFloor = hostFloorCounter;
            return true;
        }

        internal bool EnterClientAuraFloor(int myFloor)
        {
            if (clientAuraFloor == myFloor) return false;
            clientAuraFloor = myFloor;
            return true;
        }

        internal void ResetYellowChamberFloor()
        {
            remoteYellowChamberFloor = int.MinValue;
        }

        internal void ResetClientAuraFloor()
        {
            clientAuraFloor = int.MinValue;
        }
    }
}
