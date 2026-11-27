using System;
using System.Collections.Generic;
using System.Reflection;

namespace FIXTURE_VERSION
{
    internal class FloorCapacityProbe
    {
        private sealed class NetworkProjectile { }
        // PRODUCTION_FIELDS_AND_RESET

        // The installed Unity Mono HashSet has no public Capacity. Observe its backing slot
        // array in the fixture only (Count alone cannot distinguish baseline and candidate).
        private static readonly FieldInfo Slots = typeof(HashSet<uint>).GetField("slots", BindingFlags.Instance | BindingFlags.NonPublic);
        private int TombstoneCapacity { get { return ((uint[])Slots.GetValue(removedProjectileIds)).Length; } }

        private int[] Capacities()
        {
            return new int[] { scratchLiveProjectiles.Capacity, scratchRemovedProjectiles.Capacity,
                scratchRemoteProjectileStates.Capacity, TombstoneCapacity };
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static void Print(string stage, int[] slots)
        {
            Console.WriteLine("{0} {1}: hostLive={2} hostRemoved={3} clientStates={4} clientTombstones={5}",
                typeof(FloorCapacityProbe).Namespace, stage, slots[0], slots[1], slots[2], slots[3]);
        }

        // Model independent role high-water marks, not a simultaneous observed Unity frame.
        // Host scratch is cleared at tick entry, client scratch in finally; tombstones accumulate.
        private void Tick(int live, int removed, int remote)
        {
            scratchLiveProjectiles.Clear();
            scratchRemovedProjectiles.Clear();
            for (int i = 0; i < live; i++) scratchLiveProjectiles.Add(new NetworkProjectile());
            for (int i = 0; i < removed; i++) scratchRemovedProjectiles.Add((uint)i);
            for (int i = 0; i < remote; i++) scratchRemoteProjectileStates.Add(new NetworkProjectile());
            scratchRemoteProjectileStates.Clear();
        }

        private int AddTombstones(uint first, int count)
        {
            int growths = 0, previous = TombstoneCapacity;
            for (int i = 0; i < count; i++)
            {
                Check(removedProjectileIds.Add(first + (uint)i), "unexpected existing tombstone");
                int current = TombstoneCapacity;
                if (current != previous) growths++;
                previous = current;
            }
            return growths;
        }

        internal void Measure(bool candidate, bool burst)
        {
            string load = burst ? "burst" : "small";
            if (burst)
            {
                for (uint wave = 0; wave < 5; wave++)
                {
                    Tick(512, 0, 511);
                    Tick(0, 512, 0);
                    AddTombstones(1 + wave * 512, 512);
                }
                Tick(24, 8, 24); // Last host tick is not the high-water mark.
            }
            else
            {
                Tick(96, 48, 96);
                AddTombstones(1, 192);
            }
            int[] pre = Capacities();
            Print(load + " pre", pre);
            Check(removedProjectileIds.Contains((uint)(burst ? 2560 : 192)), "ledger lost before floor reset");
            // Check immediately after reset: Tick would clear the two host lists itself.
            ClearProjectileState();
            int expectedLive = candidate ? 0 : (burst ? 24 : 96);
            int expectedRemoved = candidate ? 0 : (burst ? 8 : 48);
            int[] post = Capacities();
            Print(load + " post", post);
            Check(removedProjectileIds.Count == 0 && scratchRemoteProjectileStates.Count == 0, "floor state not empty");
            Check(scratchLiveProjectiles.Count == expectedLive && scratchRemovedProjectiles.Count == expectedRemoved,
                "last host tick retention");
            Console.WriteLine("  post host live/removed count={0}/{1}", scratchLiveProjectiles.Count, scratchRemovedProjectiles.Count);
            for (int i = 0; i < post.Length; i++)
                Check(candidate && burst ? post[i] < pre[i] : post[i] == pre[i], "unexpected floor capacity: " + i);

            Tick(96, 48, 96);
            int growths = AddTombstones(1, 192);
            int[] refill = Capacities();
            Print(load + " next-floor refill", refill);
            Console.WriteLine("  next-floor tombstone growths={0}", growths);
            for (int i = 0; i < 3; i++) Check(refill[i] == post[i], "scratch regrew on ordinary refill: " + i);
            Check(removedProjectileIds.Count == 192 && scratchLiveProjectiles.Count == 96 && scratchRemovedProjectiles.Count == 48,
                "next-floor contents lost");
            if (!burst || !candidate) Check(growths == 0, "ordinary tombstone capacity churn");

            ClearProjectileState();
            Tick(96, 48, 96);
            Check(AddTombstones(1, 192) == 0, "repeated ordinary floor regrew tombstones");
            int[] repeat = Capacities();
            for (int i = 0; i < repeat.Length; i++) Check(refill[i] == repeat[i], "repeated ordinary floor regrew: " + i);
            Print(load + " repeated ordinary refill (no growth)", repeat);
        }
    }
}
