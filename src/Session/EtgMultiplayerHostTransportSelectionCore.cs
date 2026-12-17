#if !ETGM_DIFFICULTY_OFFLINE_TEST
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class HostTransportSelectionCore
        {
            private CompositeHostTransport hybridHostTransport;
            private TransportKind activeTransportKind = TransportKind.None;

            internal CompositeHostTransport Hybrid { get { return hybridHostTransport; } }
            internal TransportKind Kind { get { return activeTransportKind; } }

            internal void SelectUdp(EtgMultiplayerPlugin owner)
            {
                owner.activeTransport = owner.udpTransport;
                activeTransportKind = TransportKind.Udp;
            }

            internal void SelectSteam(EtgMultiplayerPlugin owner, ITransport steam)
            {
                owner.activeTransport = steam;
                activeTransportKind = TransportKind.Steam;
            }

            internal bool TrySelectHost(EtgMultiplayerPlugin owner, ITransport steam)
            {
                bool udpReady = owner.udpTransport != null && !owner.listenFailed
                    && owner.udpTransport.State != TransportState.Closed
                    && owner.udpTransport.State != TransportState.Failed;
                if (steam != null && udpReady)
                {
                    if (activeTransportKind == TransportKind.Hybrid && hybridHostTransport != null
                        && hybridHostTransport.HasSteam && hybridHostTransport.HasUdp)
                        return true;
                    hybridHostTransport = new CompositeHostTransport(owner.udpTransport, steam);
                    owner.activeTransport = hybridHostTransport;
                    activeTransportKind = TransportKind.Hybrid;
                }
                else if (steam != null) SelectSteam(owner, steam);
                else if (udpReady) SelectUdp(owner);
                else return false;
                return true;
            }

            internal void UnbindSteam(EtgMultiplayerPlugin owner)
            {
                owner.activeTransport = null;
                activeTransportKind = TransportKind.None;
            }

            internal void DetachSockets(EtgMultiplayerPlugin owner, ITransport sockets)
            {
                if (activeTransportKind == TransportKind.Steam && owner.activeTransport == sockets)
                    UnbindSteam(owner);
                else if (activeTransportKind == TransportKind.Hybrid)
                {
                    // Uninstall retires the composite before the receive queue is rebound.
                    hybridHostTransport = null;
                    if (owner.udpTransport != null && !owner.listenFailed) SelectUdp(owner);
                    else UnbindSteam(owner);
                }
            }

            internal void ReturnToUdpAfterSteam(EtgMultiplayerPlugin owner)
            {
                // Leave/fault uses the opposite order: rebind, publish Udp, then retire the composite.
                SelectUdp(owner);
                hybridHostTransport = null;
            }
        }
    }
}
#endif
