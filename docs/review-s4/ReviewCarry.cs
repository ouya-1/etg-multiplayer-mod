using System;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        internal static int ReviewCarry()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            // Cache boundary inputs only; these marker arrays are not wire packets.
            // ProcessHostCarry's multi-batch producer is inspected separately.
            byte[] first = new byte[] { 0, 1 };
            byte[] second = new byte[] { 2, 3 };
            p.RememberHostCarryResolve(1, first);
            p.RememberHostCarryResolve(1, second);
            bool omitted = Object.ReferenceEquals(p.hostCarryResolvePackets[1], first);
            Console.WriteLine("S4_CARRY_SECOND_BATCH_OMITTED={0} cachedBytes={1}",
                omitted, p.hostCarryResolvePackets[1].Length);
            return omitted ? 0 : 1;
        }
    }
    internal static class ReviewCarryMain
    {
        private static int Main() { return EtgMultiplayerPlugin.ReviewCarry(); }
    }
}
