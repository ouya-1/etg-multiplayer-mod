using System;

namespace EtgMultiplayer
{
    // Lease/owner/chain-link tests use their existing single-send sinks. They have no
    // batch transport; accidentally entering batch code is a test error, not a fake success.
    public partial class EtgMultiplayerPlugin
    {
        private object activeTransport { get { return null; } }
        private interface IReadySendBatch { }
        private struct TransportSendPolicy { }
        private struct SteamSocketSend { public object Peer; public TransportSendPolicy Policy; public byte[] Buffer; public int Count; }
        private long worldPacketsDroppedNoSession;
        private byte[] WrapWorldPacket(byte[] packet) { throw new NotSupportedException("batch transport not installed"); }
        private int? RejectSendTo(byte[] packet, object peer, out TransportSendPolicy policy) { throw new NotSupportedException("batch transport not installed"); }
        private void SubmitReadySends(IReadySendBatch batch, SteamSocketSend[] entries, int count, bool retry) { throw new NotSupportedException("batch transport not installed"); }
    }
}
