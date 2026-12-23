namespace EtgMultiplayer
{
    internal enum LinkState { Idle, Listening, Connecting, Connected }

    internal sealed class EtgMultiplayerConnectionStateCore
    {
        private LinkState link = LinkState.Idle;
        private string linkError = "";
        private float sinceLastRx = 999f;

        internal LinkState Link { get { return link; } }
        internal string LinkError { get { return linkError; } }
        internal float SinceLastRx { get { return sinceLastRx; } }

        // Some transitions keep the previous notice until the caller finishes teardown.
        internal void SetLink(LinkState state) { link = state; }
        internal void SetLinkError(string error) { linkError = error; }
        internal void ClearLinkError() { linkError = ""; }

        internal void SetLinkWithError(LinkState state, string error)
        {
            link = state;
            linkError = error;
        }

        internal void ResetSinceLastRx() { sinceLastRx = 0f; }
        internal void AdvanceSinceLastRx(float dt) { sinceLastRx += dt; }
        internal void SetSinceLastRx(float seconds) { sinceLastRx = seconds; }
    }
}
