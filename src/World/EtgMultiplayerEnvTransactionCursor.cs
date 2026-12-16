namespace EtgMultiplayer
{
    internal struct EnvTransactionCursor
    {
        private uint current;

        internal EnvTransactionCursor(uint current)
        {
            this.current = current;
        }

        internal uint Current { get { return current; } }

        internal uint Next()
        {
            current = current == uint.MaxValue ? 1u : current + 1u;
            return current;
        }

        internal void Observe(uint txn)
        {
            // Explicit requests use the numeric high-water mark, not ledger serial ordering.
            if (txn > current) current = txn;
        }

        internal void Reset()
        {
            current = 0u;
        }
    }
}
