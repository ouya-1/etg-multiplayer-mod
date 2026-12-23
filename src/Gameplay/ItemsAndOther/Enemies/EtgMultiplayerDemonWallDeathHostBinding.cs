using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    // Each plugin has its own receive streams and sender. The sender uses the
    // same order list that the cache census reads from the plugin's state.
    internal sealed class DemonWallDeathBinding<TCapture>
    {
        private readonly DemonWallDeathTransport receiver = new DemonWallDeathTransport();
        private readonly DemonWallDeathHost<TCapture> sender;

        internal DemonWallDeathBinding(List<TCapture> sendOrder)
        {
            sender = new DemonWallDeathHost<TCapture>(sendOrder);
        }

        internal void Receive(DemonWallDeathTransport.IHost host, byte[] data)
        {
            receiver.HandleDemonWallDeath(host, data);
        }

        internal bool TryRetain(DemonWallDeathTransport.IHost host, int id, DemonWallDeathTransport.Replica replica)
        {
            return receiver.TryRetainDemonWallDeath(host, id, replica);
        }

        internal void TickStreams(DemonWallDeathTransport.IHost host) { receiver.TickDemonWallDeathStreams(host); }
        internal void ClearStreams() { receiver.ClearDemonWallDeathStreams(); }

        internal void TickSender<TAdapter>(bool scopeReady, Dictionary<int, TCapture> captures,
            FrameWorkGovernor governor, byte revision, TAdapter adapter) where TAdapter : struct, DemonWallDeathHost<TCapture>.IAdapter
        {
            if (scopeReady) sender.Tick(Time.unscaledTime, captures, governor, revision, adapter);
        }

        internal void ClearSender() { sender.Clear(); }
    }
}
