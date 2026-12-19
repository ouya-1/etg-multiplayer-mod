// R5 offline reference: the pre-R5 template-identity and join-admission shapes.
//
// 1. The cache was keyed by (owner, tuple).  Two live enemies of the same guid
//    therefore occupied two entries for one resource, and once the table is at
//    capacity the LRU eviction can drop the duplicate while the other owner's
//    live projectile still needs that very resource.
// 2. There was no negotiated descriptor catalog: a late owner answer inlined the
//    resource (guid + tuple) instead of a negotiated id, and a client that
//    could not resolve it had no way to ask for the table.
// 3. There was no content manifest gate: any peer was admitted at the handshake,
//    and content it could not resolve surfaced later as a silently dropped
//    entity instead of an explicit join-time refusal.
public static class R5LegacyDescriptorReference
{
    // A host that tracks no live entity can answer nothing about the resource.
    // (Kept from the previous increment: the legacy path had no terminal reply.)
    public static bool CanAnswerTerminalDefinition(bool liveActor, bool hasGuid)
    {
        return false;
    }

    // The old pending path: no deadline, no overflow limit - retry forever.
    public static bool RetriesForever()
    {
        return true;
    }

    public static bool DropsUnresolvedEver()
    {
        return false;
    }

    // Owner-keyed cache: entry count grows with the number of owners, not with
    // the number of distinct resources.
    public static int EntryCount(int distinctResources, int owners)
    {
        return distinctResources * owners;
    }

    // Evicting by LRU over owner-keyed entries can remove a resource that another
    // owner still references: the pinned set is per (owner, tuple).
    public static bool EvictsStillReferenced(int distinctResources, int owners)
    {
        return owners > 1 && distinctResources > 0;
    }

    // No negotiated catalog: the descriptor travels inline.
    public static bool UsesInlineDescriptor()
    {
        return true;
    }

    public static uint NegotiatedIdFor(string guid)
    {
        return 0u;
    }

    // No join-time content gate.
    public static bool AdmitsAnyPeer()
    {
        return true;
    }

    // The pre-R5 shape rule for a join packet, verbatim: `data.Length == 40`,
    // with no revision check at all.  Two real defects follow from it - the
    // 44-byte hello of the current revision is dropped before dispatch (silent,
    // indistinguishable from a lost datagram), and a foreign-revision 40-byte
    // hello is admitted to the gate.  Discovered by the four-player foyer run,
    // not by inspection.
    public static bool AcceptsHelloShape(byte[] data)
    {
        return data != null && data.Length == 40;
    }
}
