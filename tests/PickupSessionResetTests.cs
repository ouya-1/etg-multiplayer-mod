using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool IsClient = true, shareKeyConsumed = true;
        private int pickupSpawnCursor = 5, nextPickupNetId = 42, nextDropId = 8;
        private float pickupSnapshotTimer = 3;
        private sealed class NetPickup { public object pickup; }
        private sealed class Escrow { public object pickup; }
        private sealed class PendingDrop { public Escrow escrow; }
        private sealed class PickupOutcome { public object localPickup; }
        private readonly Dictionary<int, NetPickup> netPickupsById = new Dictionary<int, NetPickup>();
        private readonly Dictionary<int, object> netPickupsByObject = new Dictionary<int, object>();
        private readonly Dictionary<int, object> pendingLocalDrops = new Dictionary<int, object>();
        private readonly Dictionary<int, object> pendingPickupSpawns = new Dictionary<int, object>();
        private readonly Dictionary<int, float> pickupSpawnRetryAt = new Dictionary<int, float>();
        private readonly HashSet<int> pickupDefinitionsLogged = new HashSet<int>();
        private readonly HashSet<int> pickupSpawnFailuresLogged = new HashSet<int>();
        private readonly HashSet<int> publishedPickupIds = new HashSet<int>();
        private readonly Dictionary<int, PendingDrop> pendingDrops = new Dictionary<int, PendingDrop>();
        private readonly Dictionary<int, PickupOutcome> pickupOutcomes = new Dictionary<int, PickupOutcome>();
        private readonly List<PickupOutcome> deferredPickupOutcomes = new List<PickupOutcome>();
        private readonly HashSet<int> completedPickupGrants = new HashSet<int>();
        private readonly HashSet<int> retiredPickupObjects = new HashSet<int>();
        private readonly HashSet<int> seenDropKeys = new HashSet<int>();
        private int destroyed;
        private void ClearPedestalViews() { }
        private void ClearPickupAcquisitions() { }
        private void ClearWorldLootState() { }
        private void ResetNpcRewardOrigins() { }
        private void DestroyGroundPickup(object pickup, string reason) { if (pickup != null) destroyed++; }
        private static int checks, failures;
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }
        public static int Main()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            PickupOutcome old = new PickupOutcome();
            plugin.deferredPickupOutcomes.Add(old);
            plugin.pickupOutcomes.Add(1, old);
            plugin.completedPickupGrants.Add(7);
            plugin.netPickupsById.Add(1, new NetPickup { pickup = new object() });
            plugin.ClearPickupState();
            Check(plugin.deferredPickupOutcomes.Count == 1 && plugin.deferredPickupOutcomes[0] == old,
                "same-session floor cleanup keeps pending reward");
            Check(plugin.pickupOutcomes.ContainsKey(1) && plugin.completedPickupGrants.Contains(7)
                && plugin.nextPickupNetId == 42, "floor cleanup preserves session outcome identity");
            Check(plugin.netPickupsById.Count == 0 && plugin.destroyed == 1, "floor pickup view cleanup unchanged");
            plugin.pendingDrops[1] = new PendingDrop { escrow = new Escrow { pickup = new object() } };
            plugin.ResetPickupSession();
            Check(plugin.deferredPickupOutcomes.Count == 0, "new session cannot drain old deferred reward");
            Check(plugin.pickupOutcomes.Count == 0 && plugin.completedPickupGrants.Count == 0
                && plugin.nextPickupNetId == 1 && plugin.nextDropId == 1, "new session resets outcome IDs together");
            Check(plugin.pendingDrops.Count == 0 && plugin.destroyed == 2, "pending drop teardown remains intact");
            PickupOutcome fresh = new PickupOutcome();
            plugin.deferredPickupOutcomes.Add(fresh);
            Check(plugin.deferredPickupOutcomes.Count == 1 && plugin.deferredPickupOutcomes[0] == fresh,
                "new deferred queue contains only current reward");
            plugin.ResetPickupSession();
            plugin.ResetPickupSession();
            Check(plugin.deferredPickupOutcomes.Count == 0, "repeated reset leaves queue empty");
            Console.WriteLine("PICKUP-RESET checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
