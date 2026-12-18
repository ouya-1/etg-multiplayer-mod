namespace EtgMultiplayer
{
    using Port = EtgMultiplayerPlugin.PacketInputAccess;

    internal static class PacketInput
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
            if (length > WireProtocol.DatagramBudget) return Port.CopyOwned(data, offset, length);
            return Port.CopyScratch(data, offset, length);
        }
    }
}
