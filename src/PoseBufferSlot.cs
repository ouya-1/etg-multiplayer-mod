namespace EtgMultiplayer
{
    // A main-thread pose slot. An outstanding slot is never shared, and fallback arrays are never retained.
    internal sealed class PoseBufferSlot
    {
        private readonly byte[] buffer;
        private bool inUse;
        internal long Hits, Fallbacks, Returns;

        internal PoseBufferSlot(int length) { buffer = new byte[length]; }
        internal byte[] Rent(int length)
        {
            if (length == buffer.Length && !inUse) { inUse = true; Hits++; return buffer; }
            Fallbacks++;
            return new byte[length];
        }
        internal void Return(byte[] owned)
        {
            if (owned == buffer) inUse = false;
            Returns++;
        }
    }
}
