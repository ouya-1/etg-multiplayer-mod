#if !ETGM_DIFFICULTY_OFFLINE_TEST
using System.Net.Sockets;

namespace EtgMultiplayer
{
    internal sealed class SessionUdpTransportOwnerCore
    {
        private UdpTransport udpTransport;
        internal UdpTransport Current { get { return udpTransport; } }

        internal bool TryStartListen(int basePort, bool explicitPort, out int boundPort,
            out SocketError lastError, out string log)
        {
            udpTransport = new UdpTransport();
            if (basePort < 1 || basePort > 65535)
            {
                boundPort = 0;
                lastError = SocketError.InvalidArgument;
                log = "Invalid Network.ListenPort " + basePort + " (expected 1-65535)";
                return false;
            }

            // Explicit ports are a connection contract; only configured ports may fall back.
            return udpTransport.TryBind(basePort, explicitPort ? 1 : 8, out boundPort, out lastError, out log);
        }

        internal void Close()
        {
            try { if (udpTransport != null) udpTransport.Dispose(); } catch { }
            udpTransport = null;
        }
    }
}
#endif
