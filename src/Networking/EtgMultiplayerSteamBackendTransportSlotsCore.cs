using System;

namespace EtgMultiplayer
{
    internal sealed class SteamBackendTransportSlotsCore
    {
        private SteamP2PTransport steamTransport;
        private SteamSocketsTransport steamSocketsTransport;

        internal SteamP2PTransport Legacy { get { return steamTransport; } }
        internal SteamSocketsTransport Sockets { get { return steamSocketsTransport; } }

        internal void InstallLegacy()
        {
            if (steamTransport == null)
                steamTransport = new SteamP2PTransport();
        }

        internal void InstallSockets(EgmNetExports exports, ulong contextToken, Func<double> clock)
        {
            if (steamSocketsTransport == null)
                steamSocketsTransport = new SteamSocketsTransport(exports, contextToken, clock);
        }

        internal void RetireSockets(SteamRoomDispositionCore disposition)
        {
            if (steamSocketsTransport != null)
            {
                try { steamSocketsTransport.Dispose(); }
                catch (Exception error) { disposition.RecordError(error.Message); }
                steamSocketsTransport = null;
            }
        }

        // The caller unbinds an active slot before disposing its transport.
        internal void RetireLegacy(SteamRoomDispositionCore disposition)
        {
            if (steamTransport == null) return;
            try { steamTransport.Dispose(); }
            catch (Exception error) { disposition.RecordError(error.Message); }
            steamTransport = null;
        }
    }
}
