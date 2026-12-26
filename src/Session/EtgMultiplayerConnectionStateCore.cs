namespace EtgMultiplayer
{
    internal enum LinkState { Idle, Listening, Connecting, Connected }

    internal sealed class EtgMultiplayerConnectionStateCore
    {
        private LinkState link = LinkState.Idle;
        private string linkError = "";
        private float sinceLastRx = 999f;
        private bool receivedThisFrame;

        internal LinkState Link { get { return link; } }
        internal string LinkError { get { return linkError; } }
        internal float SinceLastRx { get { return receivedThisFrame ? 0f : sinceLastRx; } }

        // Some transitions keep the previous notice until the caller finishes teardown.
        internal void SetLink(LinkState state) { link = state; }
        internal void SetLinkError(string error) { linkError = error; }
        internal void ClearLinkError() { linkError = ""; }

        internal void SetLinkWithError(LinkState state, string error)
        {
            link = state;
            linkError = error;
        }

        internal void ResetSinceLastRx() { receivedThisFrame = true; }

        // PumpReceive precedes TickSend. The elapsed frame belongs to the gap that
        // just ended, even if several packets arrived in the same pump.
        internal float AdvanceSinceLastRx(float dt)
        {
            sinceLastRx += dt;
            if (!receivedThisFrame) return 0f;
            float gap = sinceLastRx;
            sinceLastRx = 0f;
            receivedThisFrame = false;
            return gap;
        }

        internal void SetSinceLastRx(float seconds)
        {
            receivedThisFrame = false;
            sinceLastRx = seconds;
        }
    }
}
