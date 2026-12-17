using System;

namespace EtgMultiplayer
{
    // Only the plugin samples scaled time. Keep the clock arithmetic independent
    // of Unity and use the same tick units and sentinels as the wire.
    internal static class GoopReplayTimingRules
    {
        internal static uint ScaledTick(float scaledTime)
        {
            return unchecked((uint)(long)Math.Round((double)scaledTime * GoopWire.TicksPerSecond));
        }

        internal static uint Offset(uint localTick, uint reference)
        {
            return unchecked(localTick - reference);
        }

        internal static float Elapsed(uint newer, uint older)
        {
            return Math.Max(0, unchecked((int)(newer - older))) / (float)GoopWire.TicksPerSecond;
        }

        internal static bool ShouldObserve(bool aligned, uint sequence, uint packetSequence)
        {
            return !aligned || unchecked((int)(packetSequence - sequence)) > 0;
        }

        // Check before sampling the clock: permanent terrain has no deadline.
        internal static bool IsEternal(float lifespanSeconds)
        {
            return lifespanSeconds == float.MaxValue;
        }

        internal static uint FiniteRemainingTicks(float recordedAt, float lifespanSeconds, float scaledTime)
        {
            float remaining = recordedAt + lifespanSeconds - scaledTime;
            if (float.IsNaN(remaining) || float.IsInfinity(remaining) || remaining <= 0f)
                return GoopWire.MissingRemainingTicks;

            // Preserve the single-precision product and the extra tick even on
            // an exact boundary. The top value is reserved for eternal terrain.
            double ticks = remaining * GoopWire.TicksPerSecond;
            if (ticks >= GoopWire.EternalRemainingTicks - 1u) return GoopWire.EternalRemainingTicks - 1u;
            return (uint)ticks + 1u;
        }
    }
}
