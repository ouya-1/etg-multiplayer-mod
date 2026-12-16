namespace EtgMultiplayer
{
    // One owner per plugin. Callers keep the callbacks between these transitions.
    internal sealed class SessionAuthorityCore
    {
        private bool sessionStarted;
        private bool hosting;
        private int hostFloorCounter;
        private byte mySlot;
        private int myFloor;
        private uint sessionEpoch;

        internal bool SessionStarted { get { return sessionStarted; } }
        internal bool Hosting { get { return hosting; } }
        internal int HostFloorCounter { get { return hostFloorCounter; } }
        internal byte MySlot { get { return mySlot; } }
        internal int MyFloor { get { return myFloor; } }
        internal uint SessionEpoch { get { return sessionEpoch; } }

        internal void EnableAutoHost() { hosting = true; }

        internal void OpenHostLobby()
        {
            sessionStarted = false;
            hosting = true;
        }

        internal void PrepareJoin()
        {
            hosting = false;
            sessionStarted = false;
        }

        internal void AssignSlot(byte slot) { mySlot = slot; }
        internal void ReleaseSlot() { mySlot = 0; }

        // Epoch selection and checkpoint persistence belong to the caller.
        internal void InstallEpoch(uint epoch) { sessionEpoch = epoch; }
        internal void ResetHostFloorCounter() { hostFloorCounter = 0; }
        internal void PublishSessionStart() { sessionStarted = true; }

        internal void RestoreHost()
        {
            hosting = sessionStarted = true;
        }

        // OnCultistSessionJoinedInFoyer must still see the previous floors.
        internal void RestoreHostFloors(int generation)
        {
            hostFloorCounter = generation - 1;
            myFloor = 0;
        }

        internal void AcceptClientEpoch(uint epoch)
        {
            sessionEpoch = epoch;
            sessionStarted = true;
        }

        internal void ResetLocalFloor() { myFloor = 0; }
        internal void PublishHostFloor(int generation) { hostFloorCounter = generation; }
        internal void PublishClientFloor(int generation) { myFloor = generation; }

        // Foyer restart retains hosting and the seat. Cleanup observes the old
        // floors until ClearFloors; a full leave also releases the seat separately.
        internal void RetireRunFlags()
        {
            sessionStarted = false;
            sessionEpoch = 0;
        }

        internal void LeaveSessionFlags()
        {
            hosting = false;
            RetireRunFlags();
        }

        internal void ClearFloors() { hostFloorCounter = myFloor = 0; }

        // A3 only: one typed write per legacy alias in SessionAuthorityAccess.
        // Remove this bridge in A6 after the remaining writers use commands.
        internal void MigrationSetSessionStarted(bool value) { sessionStarted = value; }
        internal void MigrationSetHosting(bool value) { hosting = value; }
        internal void MigrationSetHostFloorCounter(int value) { hostFloorCounter = value; }
        internal void MigrationSetMySlot(byte value) { mySlot = value; }
        internal void MigrationSetMyFloor(int value) { myFloor = value; }
        internal void MigrationSetSessionEpoch(uint value) { sessionEpoch = value; }
    }
}
