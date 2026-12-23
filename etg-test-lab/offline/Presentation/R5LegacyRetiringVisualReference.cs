// R5 offline reference: the pre-R5 death visual handling.
//
// The old code started a coroutine and kept no record of it: there was no gauge,
// no disposal reason and no namespace/token check.  Consequences the offline case
// can express exactly:
//   1. nothing reports how many presentations are still in flight, so "the visual
//      finally went away" cannot be asserted at all;
//   2. a disposal that runs twice (duplicate terminal, timeout racing the clip)
//      decrements a count that does not exist - the closest old behaviour is an
//      unbounded, negative-going counter;
//   3. a presentation started before a floor change is not reclaimed, so it can
//      outlive its namespace and touch a body that a new entity owns after ids are
//      handed out again (the same-id/new-namespace hazard of R5-E02).
public static class R5LegacyRetiringVisualReference
{
    // No ledger exists: the caller cannot observe an in-flight presentation.
    public static bool HasLedger()
    {
        return false;
    }

    // The old "counter" was a bare increment/decrement pair with no idempotence:
    // disposing an unknown or already-disposed presentation still subtracted.
    public static int DisposeTwice(int active)
    {
        return active - 2;
    }

    // A presentation that was running when the floor changed kept running; nothing
    // reclaimed it, and the new floor's entity (same wire id, new namespace) is the
    // body a stale coroutine can destroy.
    public static bool ReclaimsOnReset()
    {
        return false;
    }

    public static bool ChecksInstanceToken()
    {
        return false;
    }
}
