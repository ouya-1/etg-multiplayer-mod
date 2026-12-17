namespace EtgMultiplayer
{
    // Host publication and the mirrored client flag are independent of local audio playback.
    internal sealed class BossMusicPlaybackCore
    {
        private string bossMusicTrack = "";
        private bool bossMusicPlaying;
        private float bossMusicNextSendAt;
        private bool bossMusicVictoryEnding;
        private int bossMusicStops;
        private bool clientBossMusicPlaying;

        internal string Track { get { return bossMusicTrack; } }
        internal bool Playing { get { return bossMusicPlaying; } }
        internal bool VictoryEnding { get { return bossMusicVictoryEnding; } }
        internal int Stops { get { return bossMusicStops; } }
        internal bool ClientPlaying { get { return clientBossMusicPlaying; } }

        internal void StartHostTrack(string track)
        {
            bossMusicTrack = track;
            bossMusicPlaying = true;
        }

        // The native end hook stops local playback between the state change and publication.
        internal void BeginNativeStop(bool victory)
        {
            bossMusicVictoryEnding = victory;
            bossMusicPlaying = false;
            bossMusicTrack = "";
        }

        internal void StopHostForCredits()
        {
            if (!bossMusicPlaying) return;
            bossMusicPlaying = false;
            bossMusicTrack = "";
            bossMusicVictoryEnding = true;
            PublishHostStop();
        }

        internal void PublishHostStop()
        {
            bossMusicStops++;
            RequestImmediateSend();
        }

        internal void RequestImmediateSend()
        {
            bossMusicNextSendAt = 0f;
        }

        internal bool TryScheduleSend(float now)
        {
            if (now < bossMusicNextSendAt) return false;
            bossMusicNextSendAt = now + (bossMusicPlaying ? 0.5f : 2f);
            return true;
        }

        internal void AcceptClientFrame(byte state)
        {
            clientBossMusicPlaying = state == BossMusicWire.Playing;
        }

        internal void StopClient()
        {
            clientBossMusicPlaying = false;
        }

        // ClearBossMusicState interleaves these phases with room, sequence and start-count resets.
        internal void ClearHostTrack()
        {
            bossMusicTrack = "";
            bossMusicPlaying = false;
        }

        internal void ClearHostCounters()
        {
            bossMusicNextSendAt = 0f;
            bossMusicStops = 0;
        }

        internal void ClearHostEnding()
        {
            bossMusicVictoryEnding = false;
        }
    }
}
