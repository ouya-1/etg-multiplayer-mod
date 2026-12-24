namespace EtgMultiplayer
{
    internal sealed class LobbyPanelInputSessionCore
    {
        internal const int PanelAddressLimit = 260;
        private string ipField = "127.0.0.1";
        private int panelEscapeConsumedFrame = -1;

        internal string Address { get { return ipField; } }

        // Both UI text fields enforce PanelAddressLimit. Keep spaces while editing.
        internal void SetAddress(string text)
        {
            ipField = text;
        }

        internal bool WasEscapeConsumed(int frame)
        {
            return panelEscapeConsumedFrame == frame;
        }

        internal void ConsumeEscape(int frame)
        {
            panelEscapeConsumedFrame = frame;
        }
    }
}
