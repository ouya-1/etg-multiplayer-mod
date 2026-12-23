// R5 offline reference: the pre-E03 enemy id allocation.
//
// The old code handed out `(ushort)nextEnemyId++`.  Once the counter passes 65535
// the cast wraps and the allocator silently reuses ids - including ids the clients
// still hold exact tombstones for (the F5 replay defence).  Nothing tested the
// boundary, so the wrap could only ever be found in a very long session.
public static class R5LegacyEntityIdReference
{
    public static ushort Allocate(ref int next)
    {
        ushort id = (ushort)next;
        next = next + 1;
        return id;
    }

    // The property that actually breaks: after wrapping, the allocator can hand
    // out an id equal to one that is already buried on every peer.
    public static bool ReusesBuriedId(int next, ushort buried)
    {
        int probe = next;
        return Allocate(ref probe) == buried;
    }

    // Kept for the reader: the old guard was a bare `> ushort.MaxValue` check that
    // only ran where the allocation happened, with no shared contract to test.
    public static bool HasGuard()
    {
        return false;
    }
}
