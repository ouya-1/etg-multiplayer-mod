namespace EtgMultiplayer
{
    // F5/E03: the enemy wire id is a ushort, and the id space must never wrap.  A
    // reused id collides with the exact tombstone a client still holds for the
    // previous entity (the F5 replay defence), so exhaustion is an explicit error
    // instead of a silent wrap.  Allocation is a pure function of the counter, so
    // the boundary, the exhaust path and the no-reuse property are testable
    // without a Unity process - the pre-R5 behaviour (wrap and reuse) is the
    // offline counterexample in R5LegacyEntityIdReference.
    public static class EntityIdAllocator
    {
        // Ids 0..65535 are all valid on the wire: enemy ids start at 0, so 0 is a
        // live id, never a sentinel.
        public const int Capacity = 65536;

        public static bool TryAllocate(ref int next, out ushort id)
        {
            id = 0;
            if (next < 0 || next >= Capacity) return false;
            id = (ushort)next;
            next = next + 1;
            return true;
        }
    }
}
