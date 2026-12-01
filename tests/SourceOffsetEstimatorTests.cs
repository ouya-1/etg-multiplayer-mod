using System;

namespace EtgMultiplayer
{
    internal static class SourceOffsetEstimatorTests
    {
        private static int checks, failures;

        private static void Case(string name, Func<bool> body)
        {
            checks++;
            bool passed;
            try { passed = body(); }
            catch (Exception error) { Console.WriteLine("CASE_ERROR " + name + " " + error); passed = false; }
            if (!passed) failures++;
            Console.WriteLine((passed ? "PASS " : "FAIL ") + name);
        }

        public static int Main(string[] args)
        {
            // E0（根因红灯）：主机先启动 S=12.19s 且每包有单程延迟 d_i ⇒ age=d_i-S，
            // 期望 min(age)=d_min-S=-12.17；mapped_last≈arrival_last；drift≈+Delay 在门内。
            Case("F0E-E0-negative-age-seeds", delegate
            {
                float now = 87.81f;
                float[] delay = { 0.02f, 0.06f, 0.04f, 0.02f, 0.09f, 0.03f, 0.05f, 0.02f };
                SourceOffsetEstimator estimator = new SourceOffsetEstimator();
                float lastArrival = 0f;
                uint lastSource = 0u;
                for (int i = 0; i < SourceClock.SeedPackets; i++)
                {
                    float arrival = now + i * 0.05f + delay[i];
                    uint source = SourceClock.ToMillis(arrival - delay[i] + 12.19f);
                    estimator.Observe(source, arrival);
                    lastArrival = arrival;
                    lastSource = source;
                }
                if (!estimator.Has || estimator.Samples != SourceClock.SeedPackets) return false;
                if (Math.Abs(estimator.Offset + 12.17f) > 0.003f) return false;
                float mapped = SourceClock.Map(lastSource, estimator.Offset);
                if (Math.Abs(mapped - lastArrival) > 0.005f) return false;
                float drift = mapped - (lastArrival - ProjectileMotionHistory.Delay);
                return drift > -SourceSampleClock.ClockAnomalyLimit && drift < SourceSampleClock.ClockAnomalyLimit;
            });

            // E1（回归）：同轴正小 age=+d_i ⇒ Offset≈+0.02，映射仍在门内（修复不得改变正方向）。
            Case("F0E-E1-positive-small-age", delegate
            {
                float now = 87.81f;
                float[] delay = { 0.02f, 0.06f, 0.04f, 0.02f, 0.09f, 0.03f, 0.05f, 0.02f };
                SourceOffsetEstimator estimator = new SourceOffsetEstimator();
                float lastArrival = 0f;
                uint lastSource = 0u;
                for (int i = 0; i < SourceClock.SeedPackets; i++)
                {
                    float arrival = now + i * 0.05f + delay[i];
                    uint source = SourceClock.ToMillis(arrival - delay[i]);
                    estimator.Observe(source, arrival);
                    lastArrival = arrival;
                    lastSource = source;
                }
                if (!estimator.Has || estimator.Samples != SourceClock.SeedPackets) return false;
                if (Math.Abs(estimator.Offset - 0.02f) > 0.003f) return false;
                float mapped = SourceClock.Map(lastSource, estimator.Offset);
                if (Math.Abs(mapped - lastArrival) > 0.005f) return false;
                return Math.Abs(mapped - (lastArrival - ProjectileMotionHistory.Delay))
                    < SourceSampleClock.ClockAnomalyLimit;
            });

            // E2（回归）：本端更早启动 age=+12.21 ⇒ min 口径不炸，映射在门内。
            Case("F0E-E2-positive-large-age", delegate
            {
                float now = 87.81f;
                float[] delay = { 0.02f, 0.06f, 0.04f, 0.02f, 0.09f, 0.03f, 0.05f, 0.02f };
                SourceOffsetEstimator estimator = new SourceOffsetEstimator();
                float lastArrival = 0f;
                uint lastSource = 0u;
                for (int i = 0; i < SourceClock.SeedPackets; i++)
                {
                    float arrival = now + i * 0.05f + delay[i];
                    uint source = SourceClock.ToMillis(arrival - delay[i] - 12.19f);
                    estimator.Observe(source, arrival);
                    lastArrival = arrival;
                    lastSource = source;
                }
                if (!estimator.Has || estimator.Samples != SourceClock.SeedPackets) return false;
                if (Math.Abs(estimator.Offset - 12.21f) > 0.003f) return false;
                float mapped = SourceClock.Map(lastSource, estimator.Offset);
                return Math.Abs(mapped - lastArrival) <= 0.005f;
            });

            Case("F0E-E3a-lower-bound", delegate
            {
                float now = 1000f;
                SourceOffsetEstimator inside = new SourceOffsetEstimator();
                inside.Observe(SourceClock.ToMillis(now + 300f), now);
                SourceOffsetEstimator outside = new SourceOffsetEstimator();
                outside.Observe(SourceClock.ToMillis(now + 300.01f), now);
#if PRE_FIX
                return inside.Has && inside.Samples == 1 && !outside.Has && outside.Samples == 0;
#else
                return inside.Has && inside.Samples == 1 && outside.Has && outside.Samples == 1
                    && Math.Abs(outside.Map(SourceClock.ToMillis(now + 300.01f)) - now) < 0.002f;
#endif
            });

            Case("F0E-E3b-upper-bound", delegate
            {
                float now = 1000f;
                SourceOffsetEstimator inside = new SourceOffsetEstimator();
                inside.Observe(SourceClock.ToMillis(now - 300f), now);
                SourceOffsetEstimator outside = new SourceOffsetEstimator();
                outside.Observe(SourceClock.ToMillis(now - 300.01f), now);
#if PRE_FIX
                return inside.Has && inside.Samples == 1 && !outside.Has && outside.Samples == 0;
#else
                return inside.Has && inside.Samples == 1 && outside.Has && outside.Samples == 1
                    && Math.Abs(outside.Map(SourceClock.ToMillis(now - 300.01f)) - now) < 0.002f;
#endif
            });

            // E4（非有限）：NaN/+Inf 一律不播种。
            Case("F0E-E4-nonfinite", delegate
            {
                SourceOffsetEstimator estimator = new SourceOffsetEstimator();
                estimator.Observe(0u, float.NaN);
                estimator.Observe(0u, float.PositiveInfinity);
#if !PRE_FIX
                if (estimator.RejectedAges != 2 || estimator.Attempts != 2) return false;
#endif
                return !estimator.Has && estimator.Samples == 0;
            });

            Case("F0E-E5-seed-window", delegate
            {
#if PRE_FIX
                SourceOffsetEstimator estimator = new SourceOffsetEstimator();
                float now = 500f;
                for (int i = 0; i < 6; i++)
                    estimator.Observe(SourceClock.ToMillis(now + i * 0.05f + 0.02f), now + i * 0.05f);
                estimator.Observe(SourceClock.ToMillis(now + 0.30f + 400f), now + 0.30f);
                estimator.Observe(SourceClock.ToMillis(now + 0.35f + 400f), now + 0.35f);
                for (int i = 0; i < 2; i++)
                    estimator.Observe(SourceClock.ToMillis(now + 0.40f + i * 0.05f + 0.5f),
                        now + 0.40f + i * 0.05f);
                if (!estimator.Has || estimator.Samples != SourceClock.SeedPackets) return false;
                float offset = estimator.Offset;
                estimator.Observe(SourceClock.ToMillis(now + 0.50f + 2f), now + 0.50f);
                return estimator.Offset == offset && estimator.Samples == SourceClock.SeedPackets;
#else
                SourceOffsetEstimator estimator = new SourceOffsetEstimator();
                for (uint sample = 0; sample < 8; sample++)
                    if (!estimator.Observe(10000u + sample * 50u, 20.08f + sample * 0.05f, sample + 1u)) return false;
                if (estimator.Observe(999000u, 20.48f, 9u)) return false;
                if (estimator.Samples != 8 || estimator.Watermark != 10350u) return false;
                for (uint sample = 9; sample < 30; sample++)
                    if (!estimator.Observe(10000u + sample * 50u, 20.02f + sample * 0.05f, sample + 1u)) return false;
                return estimator.Samples == 29 && Math.Abs(estimator.Offset - 10.02f) < 0.003f
                    && estimator.Recalibrations == 0;
#endif
            });

            // E6：Reset 清空旧字段（红/绿）与新计数器/Diag 快照（绿）。
            Case("F0E-E6-reset", delegate
            {
                SourceOffsetEstimator estimator = new SourceOffsetEstimator();
                estimator.Observe(SourceClock.ToMillis(1000f), 1000.5f);
                if (!estimator.Has) return false;
                estimator.Reset();
                bool cleared = !estimator.Has && estimator.Samples == 0 && estimator.Offset == 0f;
#if !PRE_FIX
                cleared = cleared && estimator.Attempts == 0 && estimator.RejectedAges == 0 && !estimator.Fallback
                    && !SourceClock.DiagSeeded && SourceClock.DiagSamples == 0 && SourceClock.DiagOffset == 0f
                    && SourceClock.DiagRejectedAges == 0 && !SourceClock.DiagFallback;
#endif
                return cleared;
            });

#if !PRE_FIX
            Case("F0E-E4b-nan-never-falls-back", delegate
            {
                SourceOffsetEstimator estimator = new SourceOffsetEstimator();
                for (int i = 0; i < SourceClock.FallbackAttempts; i++) estimator.Observe(0u, float.NaN);
                if (estimator.Has || estimator.Fallback || estimator.Offset != 0f) return false;
                if (estimator.Attempts != SourceClock.FallbackAttempts
                    || estimator.RejectedAges != SourceClock.FallbackAttempts) return false;
                estimator.Observe(0u, 400f);
                if (!estimator.Has || estimator.Fallback || estimator.Samples != 1) return false;
                if (Math.Abs(estimator.Offset - 400f) > 0.002f) return false;
                return Math.Abs(estimator.Map(0u) - 400f) <= 0.002f;
            });

            Case("F0E-E7-fallback-after-attempts", delegate
            {
                SourceOffsetEstimator estimator = new SourceOffsetEstimator();
                for (int i = 0; i < SourceClock.FallbackAttempts; i++) estimator.Observe(0u, 400f);
                if (!estimator.Has || estimator.Fallback || estimator.Samples != 1) return false;
                if (estimator.Attempts != SourceClock.FallbackAttempts
                    || estimator.RejectedAges != 0) return false;
                if (Math.Abs(estimator.Offset - 400f) > 0.002f) return false;
                if (Math.Abs(SourceClock.Map(0u, estimator.Offset) - 400f) > 0.002f) return false;
                float before = estimator.Offset;
                estimator.Observe(0u, 400.02f);
                if (estimator.Offset != before || estimator.Attempts != SourceClock.FallbackAttempts + 1) return false;
                SourceOffsetEstimator negative = new SourceOffsetEstimator();
                for (int i = 0; i < SourceClock.FallbackAttempts; i++)
                    negative.Observe(SourceClock.ToMillis(800f), 400f);   // age = 400-800 = -400
                if (!negative.Has || negative.Fallback || negative.Samples != 1) return false;
                if (Math.Abs(negative.Offset + 400f) > 0.002f) return false;
                return Math.Abs(SourceClock.Map(SourceClock.ToMillis(800f), negative.Offset) - 400f) <= 0.002f;
            });

            Case("F0E-E8-mixed-min", delegate
            {
                SourceOffsetEstimator estimator = new SourceOffsetEstimator();
                float now = 600f;
                for (int i = 0; i < 3; i++) estimator.Observe(SourceClock.ToMillis(now - 12f), now);
                float lastArrival = now;
                uint lastSource = 0u;
                for (int i = 0; i < 5; i++)
                {
                    lastArrival = now + i * 0.05f;
                    lastSource = SourceClock.ToMillis(lastArrival + 12.2f);
                    estimator.Observe(lastSource, lastArrival);
                }
                if (!estimator.Has || estimator.Samples != 4 || estimator.Recalibrations != 1) return false;
                if (Math.Abs(estimator.Offset + 12.2f) > 0.002f) return false;
                return Math.Abs(SourceClock.Map(lastSource, estimator.Offset) - lastArrival) <= 0.005f;
            });

            Case("F0E-E9-diag-snapshot", delegate
            {
                SourceOffsetEstimator estimator = new SourceOffsetEstimator();
                estimator.Reset();   // Diag* 是进程累计静态量：先清零，断言"本次会话"快照
                float now = 300f;
                for (int i = 0; i < SourceClock.SeedPackets; i++)
                    estimator.Observe(SourceClock.ToMillis(now + i * 0.05f + 12.19f), now + i * 0.05f);
                if (!SourceClock.DiagSeeded || SourceClock.DiagSamples != SourceClock.SeedPackets) return false;
                if (SourceClock.DiagRejectedAges != 0) return false;
                if (Math.Abs(SourceClock.DiagOffset + 12.19f) > 0.003f) return false;
                SourceOffsetEstimator fallback = new SourceOffsetEstimator();
                for (int i = 0; i < SourceClock.FallbackAttempts; i++) fallback.Observe(0u, 400f);
                return !SourceClock.DiagFallback && SourceClock.DiagSeeded
                    && SourceClock.DiagSamples == 1 && Math.Abs(SourceClock.DiagOffset - 400f) < 0.002f;
            });

            // F1（F0f）：静态计数用 before/after 差值断言（进程累计，禁止依赖绝对初值）。单样本 history 10 帧 ⇒ advance 1 + frozen 9；停钟帧不计；Relocate 首帧计 advance；
            // 两样本移动 history ⇒ 前进帧计 advance。
            Case("F0E-F1-freeze-advance", delegate
            {
                ProjectileMotionHistory history = new ProjectileMotionHistory();
                history.Add(5f, 5f, 0f, 10f, 1u);
                SourceSampleClock clock = new SourceSampleClock();
                clock.Seed(10f);
                long frozen0 = SourceClock.FrozenFrames, advance0 = SourceClock.AdvanceFrames;
                float x, y, z;
                for (int i = 0; i < 10; i++)
                {
                    clock.Advance(10f + (i + 1) * 0.01f, 0.01f);
                    clock.SampleTarget(history, out x, out y, out z);
                }
                if (SourceClock.AdvanceFrames != advance0 + 1 || SourceClock.FrozenFrames != frozen0 + 9) return false;
                long frozen1 = SourceClock.FrozenFrames, advance1 = SourceClock.AdvanceFrames;
                for (int i = 0; i < 2; i++)
                {
                    clock.Advance(10.10f, 0f);   // gameDelta=0：停钟帧不计数
                    clock.SampleTarget(history, out x, out y, out z);
                }
                if (SourceClock.FrozenFrames != frozen1 || SourceClock.AdvanceFrames != advance1) return false;
                clock.Relocate(20f);
                clock.SampleTarget(history, out x, out y, out z);
                if (SourceClock.AdvanceFrames != advance1 + 1) return false;
                ProjectileMotionHistory moving = new ProjectileMotionHistory();
                moving.Add(0f, 0f, 0f, 10f, 1u);
                moving.Add(10f, 0f, 0f, 10.1f, 2u);
                SourceSampleClock clock2 = new SourceSampleClock();
                clock2.Seed(10f);
                long frozen2 = SourceClock.FrozenFrames, advance2 = SourceClock.AdvanceFrames;
                clock2.SampleTarget(moving, out x, out y, out z);
                clock2.Advance(10.02f, 0.01f);
                clock2.SampleTarget(moving, out x, out y, out z);
                return SourceClock.AdvanceFrames == advance2 + 2 && SourceClock.FrozenFrames == frozen2;
            });

            // F2（F0f）：FrozenRatio = frozen/(frozen+advance)，total=0 时为 0。
            Case("F0E-F2-freeze-ratio", delegate
            {
                long frozen = SourceClock.FrozenFrames, advance = SourceClock.AdvanceFrames;
                try
                {
                    SourceClock.FrozenFrames = 3;
                    SourceClock.AdvanceFrames = 1;
                    if (Math.Abs(SourceClock.FrozenRatio() - 0.75f) > 0.0001f) return false;
                    SourceClock.FrozenFrames = 0;
                    SourceClock.AdvanceFrames = 0;
                    return SourceClock.FrozenRatio() == 0f;
                }
                finally
                {
                    SourceClock.FrozenFrames = frozen;
                    SourceClock.AdvanceFrames = advance;
                }
            });
#endif

            Console.WriteLine("SOURCE-OFFSET-ESTIMATOR checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
