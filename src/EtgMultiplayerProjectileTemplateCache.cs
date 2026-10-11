using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // R5 (plan 8.2 step 5, P2-04): the dead-owner template cache is bounded, but
    // "bounded" must not mean "delete half the table".  A template that a live or
    // pending projectile still needs is pinned; only the least recently used unpinned
    // entry may go, and when everything is pinned the caller is told (backpressure)
    // instead of silently handing a pending create a generic bullet.
    //
    // The decision is a pure function of the entries, so the offline suite can drive
    // it past the 512 boundary with 513 synthetic templates without a Unity process,
    // and the old "remove keys[0..count/2]" behaviour is a real counterexample.
    public static class ProjectileTemplateCachePolicy
    {
        // The table's capacity lives here so the product and the offline capacity
        // case (R5-P02: 513 templates) cannot drift apart: the case drives the
        // shipped decision past this exact boundary.
        public const int ResourceCapacity = 512;

        // R5 (8.2.4/8.2.5): the shipped decision works on resource keys with
        // reference counts - an entry is pinned while any live or pending
        // projectile references it, whatever owner that projectile belongs to.
        public static int SelectVictim(ProjectileResourceKey[] keys, float[] lastUse, int[] refs)
        {
            if (keys == null || keys.Length == 0) return -1;
            int victim = -1;
            float oldest = float.MaxValue;
            for (int i = 0; i < keys.Length; i++)
            {
                if (refs != null && i < refs.Length && refs[i] > 0) continue;
                float used = lastUse != null && i < lastUse.Length ? lastUse[i] : 0f;
                // Strictly older wins; ties keep the lower index so the choice is
                // deterministic for the same input (a run must be reproducible).
                if (victim >= 0 && used >= oldest) continue;
                oldest = used;
                victim = i;
            }
            return victim;
        }

        // The pre-R5 decision shape, kept so the contract suite can show why the
        // owner-keyed table was wrong: it holds one entry per (owner, tuple), so
        // two identical owners pin two entries and an eviction can drop the
        // resource a live projectile of the other owner still needs.
        public static int SelectVictim(ProjectileTemplateKey[] keys, float[] lastUse, bool[] pinned)
        {
            if (keys == null || keys.Length == 0) return -1;
            int victim = -1;
            float oldest = float.MaxValue;
            for (int i = 0; i < keys.Length; i++)
            {
                if (pinned != null && i < pinned.Length && pinned[i]) continue;
                float used = lastUse != null && i < lastUse.Length ? lastUse[i] : 0f;
                if (victim >= 0 && used >= oldest) continue;
                oldest = used;
                victim = i;
            }
            return victim;
        }

        // The old behaviour, kept only so the contract suite can show it dropping a
        // pinned entry: the first half of the key list is removed wholesale.
        public static int LegacyUnpinnedVictimCount(int count)
        {
            return count / 2;
        }
    }
}
