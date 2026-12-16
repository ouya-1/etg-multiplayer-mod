namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly SessionAuthorityCore sessionAuthority = new SessionAuthorityCore();

        // Preserve the original difficulty-test visibility of the Mod/heartbeat aliases.
#if !ETGM_DIFFICULTY_OFFLINE_TEST
        private bool sessionStarted
        {
            get { return sessionAuthority.SessionStarted; }
            set { sessionAuthority.MigrationSetSessionStarted(value); }
        }

        private bool hosting
        {
            get { return sessionAuthority.Hosting; }
            set { sessionAuthority.MigrationSetHosting(value); }
        }

        private int hostFloorCounter
        {
            get { return sessionAuthority.HostFloorCounter; }
            set { sessionAuthority.MigrationSetHostFloorCounter(value); }
        }

        private byte mySlot
        {
            get { return sessionAuthority.MySlot; }
            set { sessionAuthority.MigrationSetMySlot(value); }
        }

        private int myFloor
        {
            get { return sessionAuthority.MyFloor; }
            set { sessionAuthority.MigrationSetMyFloor(value); }
        }
#endif

        // Temporary setters forward the remaining A4/A5 writers; A6 removes them.
        private uint sessionEpoch
        {
            get { return sessionAuthority.SessionEpoch; }
            set { sessionAuthority.MigrationSetSessionEpoch(value); }
        }
    }
}
