namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Entry is a caller decision: even an exact array can arrive through Slice.
        internal enum PacketEntry { Whole, Slice, Shape }

        private static class PacketInput
        {
            internal static PacketSlice Slice(byte[] data, int offset, int length)
            {
                return new PacketSlice(data, offset, length);
            }

            // Prechecked range, synchronous validation only: scratch must not escape.
            // The pose batch (0x0A) keeps its own budget and unconditional slice copy.
            internal static byte[] Exact(byte[] data, int offset, int length)
            {
                if (offset == 0 && length == data.Length) return data;
                if (length > WireProtocol.DatagramBudget) return CopyPacket(data, offset, length);
                return CompletePacketScratch.Copy(data, offset, length);
            }
        }
    }
}
