namespace EtgMultiplayer
{
    internal static class PacketInput
    {
        [System.ThreadStatic] private static byte[][] buffers;

        // The next synchronous borrow at this length on this thread overwrites the buffer.
        internal static byte[] BorrowCopy(byte[] data, int offset, int length)
        {
            if (buffers == null) buffers = new byte[WireProtocol.DatagramBudget + 1][];
            byte[] scratch = buffers[length];
            if (scratch == null) scratch = buffers[length] = new byte[length];
            System.Buffer.BlockCopy(data, offset, scratch, 0, length);
            return scratch;
        }

        internal static PacketSlice Slice(byte[] data, int offset, int length)
        {
            return new PacketSlice(data, offset, length);
        }

        // Prechecked range, synchronous validation only: scratch must not escape.
        // The pose batch (0x0A) keeps its own budget and unconditional slice copy.
        internal static byte[] Exact(byte[] data, int offset, int length)
        {
            if (offset == 0 && length == data.Length) return data;
            if (length > WireProtocol.DatagramBudget) return PacketValidationDispatcher.CopyPacket(data, offset, length);
            return BorrowCopy(data, offset, length);
        }
    }
}
