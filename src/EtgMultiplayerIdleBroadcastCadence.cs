namespace EtgMultiplayer
{
    internal struct IdleBroadcastCadence
    {
        private const float IdleInterval = 2f, TerminalRetrySeconds = 0.35f;
        private bool wasActive;
        private float terminalUntil, nextIdle;

        internal bool ShouldSend(float now, bool active)
        {
            if (active)
            {
                wasActive = true;
                return true;
            }
            if (wasActive)
            {
                wasActive = false;
                terminalUntil = now + TerminalRetrySeconds;
            }
            if (now >= terminalUntil && now < nextIdle) return false;
            nextIdle = now + IdleInterval;
            return true;
        }
    }
}
