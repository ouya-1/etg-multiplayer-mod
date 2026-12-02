using System;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = WireProtocol.Magic;
        private readonly StateFrameCoalesceWire.CoalescedSubPacket[] coalescedUnpackScratch =
            new StateFrameCoalesceWire.CoalescedSubPacket[StateFrameCoalesceWire.MaxSubPackets];

        private static bool IsCompletePacket(byte[] packet)
        { throw new InvalidOperationException("Reflection must use the projected range validator, not legacy fallback."); }

        private bool TryGetClientWorldSender(PeerHandle source, byte opcode, out Peer connection)
        { throw new InvalidOperationException("Coalesced packet sender lookup is outside this fixture."); }

        private void DispatchStateCoalescedBatch(byte[] packet, PeerHandle source, bool client, int count)
        { throw new InvalidOperationException("Coalesced packet dispatch is outside this fixture."); }
    }
}
