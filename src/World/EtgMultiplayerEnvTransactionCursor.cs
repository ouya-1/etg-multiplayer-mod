namespace EtgMultiplayer
{
    // The plugin owns one readonly reference. A readonly mutable struct would advance a copy.
    internal sealed class EtgMultiplayerEnvTransactionCursor
    {
        private EnvTransactionCursor cursor;

        internal uint Current { get { return cursor.Current; } }

        internal uint Resolve(uint txn)
        {
            if (txn == 0u) return cursor.Next();
            cursor.Observe(txn);
            return txn;
        }

        internal void Reset() { cursor.Reset(); }
    }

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
