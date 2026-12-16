namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly SessionAuthorityCore sessionAuthority = new SessionAuthorityCore();

        // Preserve the original difficulty-test visibility of the Mod/heartbeat aliases.
#if !ETGM_DIFFICULTY_OFFLINE_TEST
        private bool sessionStarted { get { return sessionAuthority.SessionStarted; } }
        private bool hosting { get { return sessionAuthority.Hosting; } }
        private int hostFloorCounter { get { return sessionAuthority.HostFloorCounter; } }
        private byte mySlot { get { return sessionAuthority.MySlot; } }
        private int myFloor { get { return sessionAuthority.MyFloor; } }
#endif
        private uint sessionEpoch { get { return sessionAuthority.SessionEpoch; } }
    }
}
