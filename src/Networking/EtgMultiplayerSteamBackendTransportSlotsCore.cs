using System;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class SteamBackendTransportSlotsCore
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

            internal void RetireSockets(EtgMultiplayerPlugin owner)
            {
                owner.hostTransportSelection.DetachSockets(owner, steamSocketsTransport);
                owner.stateCoalescer.Clear();
                if (steamSocketsTransport != null)
                {
                    try { steamSocketsTransport.Dispose(); }
                    catch (Exception error) { owner.steamRoomDisposition.RecordError(error.Message); }
                    steamSocketsTransport = null;
                }
            }

            internal void RetireLegacy(EtgMultiplayerPlugin owner)
            {
                if (steamTransport != null)
                {
                    if (ReferenceEquals(owner.activeTransport, steamTransport))
                        owner.hostTransportSelection.UnbindSteam(owner);
                    try { steamTransport.Dispose(); }
                    catch (Exception error) { owner.steamRoomDisposition.RecordError(error.Message); }
                    steamTransport = null;
                }
            }
        }
    }
}
