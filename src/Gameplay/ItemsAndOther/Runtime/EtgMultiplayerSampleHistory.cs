using System;

namespace EtgMultiplayer
{
    // Short render history for one interpolated entity (plan section 6.2/6.3:
    // "每实体 pending 状态初始保留最多 2 份有效新样本；渲染层独立保留 3 个带
    // 时间的样本" and "速度和插值比例使用实际采样时间差，不仍假设固定 50ms").
    //
    // Samples are ordered by the per-entity source sequence (F2/F3): a sample
    // with an older or equal sequence never moves the history backwards, and a
    // retransmission of the newest sequence replaces that sample in place.
    // Interpolation uses the real time difference between the two newest
    // samples.  Extrapolation past the newest sample blends the last two
    // segments and is capped, so a stalled stream cannot invent long fast
    // movement.
    public sealed class PositionSampleHistory
    {
        public const int Capacity = 3;
        private const float MaxExtrapolationSeconds = 0.25f;
        private const float MaxContinuousStepSquared = 64f;
        private readonly float[] x = new float[Capacity];
        private readonly float[] y = new float[Capacity];
        private readonly float[] time = new float[Capacity];
        private readonly uint[] seq = new uint[Capacity];
        private int count;
        private int first; // index of the oldest sample
        // Source snapshot cadence (players 20Hz = 0.05s, enemies 10Hz = 0.1s).
        // When several source samples of one entity are applied in the same
        // local frame (a backlog draining), they were taken this interval
        // apart, so the render times keep that spacing instead of collapsing
        // to zero and inventing unbounded segment velocity.
        private readonly float minSampleInterval;

        public PositionSampleHistory(float minSampleIntervalSeconds)
        {
            minSampleInterval = Math.Max(0.001f, minSampleIntervalSeconds);
        }

        public PositionSampleHistory() : this(0.05f) { }

        public int Count { get { return count; } }

        // Serial-number ordering: newer is within the forward half space of
        // the reference, so a wrap from 0xFFFFFFFF to 0 counts as newer.
        public static bool IsSeqNewer(uint candidate, uint reference)
        {
            unchecked { return candidate != reference && (int)(candidate - reference) > 0; }
        }

        public void Clear()
        {
            count = 0;
            first = 0;
        }

        // Keep source spacing for velocity, but measure prediction age on the
        // receiver clock. A drained backlog can leave source render stamps ahead
        // of that clock long after normal arrivals resume.
        public bool TrySampleFromAge(float age, out float positionX, out float positionY,
            out float velocityX, out float velocityY)
        {
            positionX = positionY = velocityX = velocityY = 0f;
            if (count == 0) return false;
            int newest = (first + count - 1) % Capacity;
            positionX = x[newest]; positionY = y[newest];
            if (count < 3) return true;
            // Match the player's existing 8-unit presentation snap boundary. A
            // teleport must leave both velocity segments before prediction resumes.
            for (int i = 1; i < count; i++)
            {
                int prior = (first + i - 1) % Capacity;
                int current = (first + i) % Capacity;
                float dx = x[current] - x[prior], dy = y[current] - y[prior];
                if (dx * dx + dy * dy <= MaxContinuousStepSquared) continue;
                return true;
            }
            int middle = (newest - 1 + Capacity) % Capacity;
            int older = (newest - 2 + Capacity) % Capacity;
            float recentDt = Math.Max(0.0001f, time[newest] - time[middle]);
            float priorDt = Math.Max(0.0001f, time[middle] - time[older]);
            float recentX = (x[newest] - x[middle]) / recentDt;
            float recentY = (y[newest] - y[middle]) / recentDt;
            float priorX = (x[middle] - x[older]) / priorDt;
            float priorY = (y[middle] - y[older]) / priorDt;
            float changeX = recentX - priorX, changeY = recentY - priorY;
            float lowerSpeedSquared = Math.Min(recentX * recentX + recentY * recentY,
                priorX * priorX + priorY * priorY);
            // Small corrections can also resemble extreme velocity. Require two
            // compatible segments: at most 2x speed, or 60 degrees at equal speed.
            if (changeX * changeX + changeY * changeY > lowerSpeedSquared * 1.0001f + 0.000001f)
                return true;
            if (float.IsNaN(age) || float.IsInfinity(age)) age = 0f;
            age = Math.Max(0f, Math.Min(age, MaxExtrapolationSeconds));
            return TrySample(time[newest] + age, out positionX, out positionY, out velocityX, out velocityY);
        }

        // Returns true when the sample was admitted (appended, or replaced the
        // newest sample as a same-source revision).
        public bool Add(float sampleX, float sampleY, float sampleTime, uint sampleSeq)
        {
            if (count > 0)
            {
                int newest = (first + count - 1) % Capacity;
                if (sampleSeq == seq[newest])
                {
                    // Same source sample: a later revision replaces it in
                    // place and keeps its render time, so the real segment
                    // spacing survives the retransmission.
                    x[newest] = sampleX;
                    y[newest] = sampleY;
                    return true;
                }
                if (!IsSeqNewer(sampleSeq, seq[newest])) return false; // never move history backwards
                if (sampleTime <= time[newest])
                {
                    // F2: the packets arrived in the same local frame, but the
                    // source took them at least one cadence apart.  Preserve
                    // that spacing; a zero interval would clamp to 0.0001s and
                    // present the movement as an enormous velocity spike.
                    sampleTime = time[newest] + minSampleInterval;
                }
            }
            if (count < Capacity)
            {
                int slot = (first + count) % Capacity;
                x[slot] = sampleX;
                y[slot] = sampleY;
                time[slot] = sampleTime;
                seq[slot] = sampleSeq;
                count++;
                return true;
            }
            // Full: drop the oldest and append.
            x[first] = sampleX;
            y[first] = sampleY;
            time[first] = sampleTime;
            seq[first] = sampleSeq;
            first = (first + 1) % Capacity;
            return true;
        }

        // Returns false when the history cannot describe a position (empty).
        public bool TrySample(float now, out float positionX, out float positionY,
            out float velocityX, out float velocityY)
        {
            positionX = 0f;
            positionY = 0f;
            velocityX = 0f;
            velocityY = 0f;
            if (count == 0) return false;
            int newest = (first + count - 1) % Capacity;
            if (count == 1)
            {
                positionX = x[newest];
                positionY = y[newest];
                return true;
            }
            int previous = (newest - 1 + Capacity) % Capacity;
            float dt = time[newest] - time[previous];
            if (dt <= 0.0001f) dt = 0.0001f;
            float velocitySegmentX = (x[newest] - x[previous]) / dt;
            float velocitySegmentY = (y[newest] - y[previous]) / dt;
            // Blend the last two segments when three samples exist: a single
            // pair is noisy under jitter, and the plan asks for a short history
            // rather than a two-point velocity.
            if (count >= 3)
            {
                int older = (newest - 2 + Capacity) % Capacity;
                float dt2 = time[previous] - time[older];
                if (dt2 > 0.0001f)
                {
                    velocitySegmentX = 0.5f * (velocitySegmentX
                        + (x[previous] - x[older]) / dt2);
                    velocitySegmentY = 0.5f * (velocitySegmentY
                        + (y[previous] - y[older]) / dt2);
                }
            }
            float age = now - time[newest];
            if (age <= 0f)
            {
                // A sample stamped at/after now (same-frame backlog drain or
                // clock skew): render the newest position instead of
                // interpolating backwards or inventing a step.
                positionX = x[newest];
                positionY = y[newest];
                velocityX = velocitySegmentX;
                velocityY = velocitySegmentY;
                return true;
            }
            float step = Math.Min(age, MaxExtrapolationSeconds);
            positionX = x[newest] + velocitySegmentX * step;
            positionY = y[newest] + velocitySegmentY * step;
            velocityX = velocitySegmentX;
            velocityY = velocitySegmentY;
            return true;
        }
    }
}
