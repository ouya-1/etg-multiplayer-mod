using System;
using System.IO;

namespace EtgMultiplayer
{
    public static class SteamEventWait1907
    {
        // The library references the host's public ITransport; its two actual implementations
        // are private/internal. No second copy of the interface or connection API in this DLL.
        public static void MeasureAttached(bool sender, ITransport adapter, PeerHandle admittedPeer,
            Guid run, bool bufferLegacyShot, Action pump, TextWriter log)
        {
            string name = adapter.GetType().FullName;
            bool legacy = name == "EtgMultiplayer.EtgMultiplayerPlugin+SteamP2PTransport";
            if ((!legacy && name != "EtgMultiplayer.SteamSocketsTransport") || (!legacy && bufferLegacyShot)
                || !admittedPeer.IsValid || run == Guid.Empty || pump == null)
                throw new ArgumentException("Requires a product Steam adapter, admitted peer, run ID and callback pump; buffering is Legacy-only.");
            EventWait1907.Run(sender, adapter, admittedPeer, run, bufferLegacyShot, pump, log, false);
        }
    }
}
