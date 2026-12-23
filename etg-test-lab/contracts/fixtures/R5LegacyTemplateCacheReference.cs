using EtgMultiplayer;

// R5 offline reference: the template cache policy that shipped before this batch -
// when the dictionary reached its capacity it removed the first count/2 keys, which
// could include a template a live or pending projectile still needed.
public static class R5LegacyTemplateCacheReference
{
    public static int DroppedKeys(int count)
    {
        return count / 2;
    }

    public static bool VictimIsUnpinned(int count, bool[] pinned)
    {
        // The legacy code never consulted the pinned set at all.
        int drops = DroppedKeys(count);
        for (int i = 0; i < drops && i < pinned.Length; i++) if (pinned[i]) return false;
        return true;
    }
}
