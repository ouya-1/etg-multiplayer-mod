using System.Net;

namespace EtgMultiplayer
{
    internal sealed class LobbyPanelInputSessionCore
    {
        internal const int PanelAddressLimit = 64;
        private string ipField = "127.0.0.1";
        private int panelEscapeConsumedFrame = -1;

        internal string Address { get { return ipField; } }

        internal void UseCommandLineTarget(IPEndPoint target)
        {
            ipField = target.Address.ToString();
        }

        // Both UI text fields enforce PanelAddressLimit. Keep spaces while editing.
        internal void AcceptPanelEdit(string text)
        {
            ipField = text;
        }

        internal void RecordConnectionAddress(string address)
        {
            ipField = address.Trim();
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
