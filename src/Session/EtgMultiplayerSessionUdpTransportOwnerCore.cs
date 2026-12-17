#if !ETGM_DIFFICULTY_OFFLINE_TEST
using System.Net.Sockets;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class SessionUdpTransportOwnerCore
        {
            private UdpTransport udpTransport;
            internal UdpTransport Current { get { return udpTransport; } }

            internal bool TryStartListen(int basePort, bool explicitPort, out int boundPort,
                out SocketError lastError, out string log)
            {
                // Explicit ports are a connection contract; only configured ports may fall back.
                udpTransport = new UdpTransport();
                return udpTransport.TryBind(basePort, explicitPort ? 1 : 8, out boundPort, out lastError, out log);
            }

            internal void Close()
            {
                try { if (udpTransport != null) udpTransport.Dispose(); } catch { }
                udpTransport = null;
            }
        }
    }
}
#endif
