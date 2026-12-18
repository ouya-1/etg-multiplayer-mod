#if !ETGM_DIFFICULTY_OFFLINE_TEST
using TransportKind = EtgMultiplayer.EtgMultiplayerPlugin.TransportKind;

namespace EtgMultiplayer
{
    internal interface IHostTransportBinding
    {
        ITransport Udp { get; }
        bool ListenFailed { get; }
        ITransport Active { get; set; }
    }

    internal sealed class HostTransportSelectionCore
    {
        private CompositeHostTransport hybridHostTransport;
        private TransportKind activeTransportKind = TransportKind.None;

        internal CompositeHostTransport Hybrid { get { return hybridHostTransport; } }
        internal TransportKind Kind { get { return activeTransportKind; } }

        internal void SelectUdp(IHostTransportBinding binding)
        {
            binding.Active = binding.Udp;
            activeTransportKind = TransportKind.Udp;
        }

        internal void SelectSteam(IHostTransportBinding binding, ITransport steam)
        {
            binding.Active = steam;
            activeTransportKind = TransportKind.Steam;
        }

        internal bool TrySelectHost(IHostTransportBinding binding, ITransport steam)
        {
            bool udpReady = binding.Udp != null && !binding.ListenFailed
                && binding.Udp.State != TransportState.Closed
                && binding.Udp.State != TransportState.Failed;
            if (steam != null && udpReady)
            {
                if (activeTransportKind == TransportKind.Hybrid && hybridHostTransport != null
                    && hybridHostTransport.HasSteam && hybridHostTransport.HasUdp)
                    return true;
                hybridHostTransport = new CompositeHostTransport(binding.Udp, steam);
                binding.Active = hybridHostTransport;
                activeTransportKind = TransportKind.Hybrid;
            }
            else if (steam != null) SelectSteam(binding, steam);
            else if (udpReady) SelectUdp(binding);
            else return false;
            return true;
        }

        internal void UnbindSteam(IHostTransportBinding binding)
        {
            binding.Active = null;
            activeTransportKind = TransportKind.None;
        }

        internal void DetachSockets(IHostTransportBinding binding, ITransport sockets)
        {
            if (activeTransportKind == TransportKind.Steam && binding.Active == sockets)
                UnbindSteam(binding);
            else if (activeTransportKind == TransportKind.Hybrid)
            {
                // Uninstall retires the composite before the receive queue is rebound.
                hybridHostTransport = null;
                if (binding.Udp != null && !binding.ListenFailed) SelectUdp(binding);
                else UnbindSteam(binding);
            }
        }

        internal void ReturnToUdpAfterSteam(IHostTransportBinding binding)
        {
            // Leave/fault uses the opposite order: rebind, publish Udp, then retire the composite.
            SelectUdp(binding);
            hybridHostTransport = null;
        }
    }
}
#endif
