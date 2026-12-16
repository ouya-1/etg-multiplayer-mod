namespace EtgMultiplayer
{
    // Ages are measured only after the caller checks ordinal <= watermark.
    // The namespace/binding owns the lifetime; this code has no Unity side effects.
    internal static class ActiveEffectRetirementRules
    {
        internal static bool IsOutside(uint age)
        {
            return age >= 64u;
        }

        internal static bool IsMarked(ulong retired, uint age)
        {
            return !IsOutside(age) && (retired & (1UL << (int)age)) != 0;
        }

        internal static ulong Advance(ulong retired, uint distance)
        {
            return IsOutside(distance) ? 1UL : (retired << (int)distance) | 1UL;
        }

        internal static ulong Mark(ulong retired, uint age)
        {
            return IsOutside(age) ? retired : retired | (1UL << (int)age);
        }
    }
}
