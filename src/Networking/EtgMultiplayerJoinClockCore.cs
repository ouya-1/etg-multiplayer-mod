namespace EtgMultiplayer
{
    internal sealed class EtgMultiplayerJoinClockCore
    {
        private float networkConnectStarted;
        private float networkConnectedAt = -1f;

        internal float ConnectStarted { get { return networkConnectStarted; } }
        internal float ConnectedAt { get { return networkConnectedAt; } }

        internal void BeginAttempt(float unscaledTime)
        {
            networkConnectStarted = unscaledTime;
            ResetConnectedAt();
        }

        // Waiting for recovery restarts the lobby delay, not the connection timeout.
        internal void ResetConnectedAt() { networkConnectedAt = -1f; }
        internal void MarkConnected(float unscaledTime) { networkConnectedAt = unscaledTime; }
    }
}
