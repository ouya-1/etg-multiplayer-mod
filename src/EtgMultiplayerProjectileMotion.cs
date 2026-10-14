using System;

namespace EtgMultiplayer
{
    // BulletScriptBehavior velocity is a one-frame correction, not a trajectory.
    // Keep a short position history without per-sample or per-frame allocations.
    internal struct ProjectileMotionHistory
    {
        internal const float Delay = 0.075f;
        private struct Sample
        {
            internal float x, y, z, time;
        }
        private Sample a, b, c, d;
        private int count;
        private uint sequence;

        internal int Count { get { return count; } }

        private Sample At(int index)
        {
            if (index == 0) return a;
            if (index == 1) return b;
            return index == 2 ? c : d;
        }

        private void Set(int index, Sample value)
        {
            if (index == 0) a = value;
            else if (index == 1) b = value;
            else if (index == 2) c = value;
            else d = value;
        }

        internal bool Add(float x, float y, float z, float time, uint incoming)
        {
            if (!Finite(x) || !Finite(y) || !Finite(z) || !Finite(time)) return false;
            if (count > 0 && unchecked((int)(incoming - sequence)) <= 0) return false;
            Sample sample = new Sample { x = x, y = y, z = z, time = time };
            sequence = incoming;
            if (count > 0 && time <= At(count - 1).time)
            {
                // A coalesced arrival has no measured duration. Do not manufacture
                // a future clock or derive a velocity by dividing by near-zero time.
                sample.time = At(count - 1).time;
                Set(count - 1, sample);
            }
            else if (count < 4) Set(count++, sample);
            else { a = b; b = c; c = d; d = sample; }
            return true;
        }

        internal bool TrySample(float time, out float x, out float y, out float z)
        {
            x = y = z = 0;
            if (count == 0) return false;
            Sample result = At(count - 1);
            if (Finite(time))
            {
                if (time <= a.time) result = a;
                else
                {
                    for (int i = 1; i < count; i++)
                    {
                        Sample next = At(i);
                        if (time > next.time) continue;
                        Sample previous = At(i - 1);
                        double t = Math.Max(0, Math.Min(1, (time - previous.time) / (next.time - previous.time)));
                        result.x = (float)(previous.x + ((double)next.x - previous.x) * t);
                        result.y = (float)(previous.y + ((double)next.y - previous.y) * t);
                        result.z = (float)(previous.z + ((double)next.z - previous.z) * t);
                        break;
                    }
                }
            }
            // A missing packet holds the last authoritative point; never free-fly.
            x = result.x; y = result.y; z = result.z;
            return true;
        }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
