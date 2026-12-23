namespace EtgMultiplayer
{
    // Local playback is distinct from the host's published track and client mirror.
    internal sealed class EtgMultiplayerBossLocalPlaybackCore
    {
        private bool bossMusicApplying;
        private bool hostLocalBossMusicActive;
        private int hostLocalBossMusicRoomX, hostLocalBossMusicRoomY;
        private int hostLocalBossMusicOwnerId;
        private string hostLocalBossMusicTrack = "";

        internal bool Applying { get { return bossMusicApplying; } }
        internal bool Active { get { return hostLocalBossMusicActive; } }
        internal int RoomX { get { return hostLocalBossMusicRoomX; } }
        internal int RoomY { get { return hostLocalBossMusicRoomY; } }
        internal int OwnerId { get { return hostLocalBossMusicOwnerId; } }
        internal string Track { get { return hostLocalBossMusicTrack; } }

        // Synchronous native callbacks use a boolean gate, not a nesting counter.
        internal void BeginApply() { bossMusicApplying = true; }
        internal void EndApply() { bossMusicApplying = false; }

        internal void Capture(int roomX, int roomY, int ownerId, string track)
        {
            hostLocalBossMusicActive = true;
            hostLocalBossMusicRoomX = roomX;
            hostLocalBossMusicRoomY = roomY;
            hostLocalBossMusicOwnerId = ownerId;
            hostLocalBossMusicTrack = track;
        }

        internal void Stop()
        {
            hostLocalBossMusicActive = false;
            hostLocalBossMusicTrack = "";
        }

        internal void ResetSnapshot()
        {
            Stop();
            hostLocalBossMusicRoomX = hostLocalBossMusicRoomY = 0;
            hostLocalBossMusicOwnerId = 0;
        }
    }
}
