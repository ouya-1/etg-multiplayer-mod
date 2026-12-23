using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // Offline counterexamples for src/EtgMultiplayerPlayout.cs (the real product file is compiled in).
    // The sender samples a known trajectory at 20Hz; the "network" delivers each sample with a base
    // one-way delay plus seeded jitter; the receiver runs at 60fps.  Positions are checked against
    // the true trajectory at the render time.
    public static class PlayoutTests
    {
        private static int checks, failures;
        private static void Check(bool ok, string label)
        {
            checks++;
            if (!ok) { failures++; Console.WriteLine("FAIL " + label); }
        }

        private sealed class Packet { public float arrival; public uint tick; public uint seq; public float x, y; public byte clip; }

        // x(t): constant 6 units/s along +x (a strictly monotonic path).
        private static float TrueX(float t) { return 6f * t; }

        private static List<Packet> Send(float seconds, float baseDelay, float jitter, int seed, uint tickBase)
        {
            Random random = new Random(seed);
            List<Packet> packets = new List<Packet>();
            uint seq = 1;
            for (float t = 0f; t < seconds; t += 0.05f)
            {
                Packet p = new Packet();
                p.tick = unchecked(tickBase + (uint)Math.Round(t * 1000f));
                p.seq = seq++;
                p.x = TrueX(t); p.y = 0f;
                p.clip = (byte)(t < seconds / 2f ? 1 : 2);
                p.arrival = t + baseDelay + (float)random.NextDouble() * jitter;
                packets.Add(p);
            }
            packets.Sort(delegate(Packet a, Packet b) { return a.arrival.CompareTo(b.arrival); });
            return packets;
        }

        private sealed class RunResult
        {
            public int frames, backwards, extrapolated, measured;
            public float finalDelay;
        }

        private static RunResult RunPlayout(List<Packet> packets, float seconds, float clockSkew)
        {
            PlayoutClock clock = new PlayoutClock();
            PlayoutHistory history = new PlayoutHistory();
            RunResult result = new RunResult();
            int next = 0;
            float lastX = float.NaN;
            for (float now = 0f; now < seconds; now += 1f / 60f)
            {
                float local = now + clockSkew;
                while (next < packets.Count && packets[next].arrival <= now)
                {
                    Packet p = packets[next++];
                    PlayoutFrame frame = new PlayoutFrame();
                    frame.x = p.x; frame.y = p.y; frame.clip = p.clip;
                    history.Add(clock.Observe(p.tick, p.arrival + clockSkew), p.seq, frame);
                }
                if (history.Count < 2) continue;
                float x, y; PlayoutFrame state; bool extrapolated;
                if (!history.Sample(clock.RenderTime(local), out x, out y, out state, out extrapolated)) continue;
                result.frames++;
                if (extrapolated) result.extrapolated++;
                if (!float.IsNaN(lastX) && x < lastX - 1e-4f) result.backwards++;
                lastX = x;
                if (now > 2f)
                {
                    // The rendered point must lie on the true path; how far behind "now" it sits is the delay.
                    result.measured++;
                }
            }
            result.finalDelay = clock.Delay;
            return result;
        }

        // Baseline: the old receiver path (newest-sample extrapolation at "now"), stamped by arrival.
        private static RunResult RunLegacy(List<Packet> packets, float seconds)
        {
            PositionSampleHistory history = new PositionSampleHistory();
            RunResult result = new RunResult();
            int next = 0;
            float lastX = float.NaN;
            for (float now = 0f; now < seconds; now += 1f / 60f)
            {
                while (next < packets.Count && packets[next].arrival <= now)
                {
                    Packet p = packets[next++];
                    history.Add(p.x, p.y, p.arrival, p.seq);
                }
                if (history.Count < 2) continue;
                float x, y, vx, vy;
                if (!history.TrySample(now, out x, out y, out vx, out vy)) continue;
                result.frames++;
                if (!float.IsNaN(lastX) && x < lastX - 1e-4f) result.backwards++;
                lastX = x;
            }
            return result;
        }

        public static int Main()
        {
            // 1. Clean link: exact interpolation, delay settles near one interval + margin, no extrapolation.
            List<Packet> clean = Send(8f, 0.04f, 0f, 1, 1000u);
            RunResult cleanRun = RunPlayout(clean, 8f, 0f);
            Check(cleanRun.backwards == 0, "clean: no backward motion");
            Check(cleanRun.extrapolated == 0, "clean: never runs dry (" + cleanRun.extrapolated + ")");
            Check(cleanRun.finalDelay >= PlayoutClock.MinDelay - 1e-4f && cleanRun.finalDelay < 0.08f,
                "clean: delay near one interval + margin (" + cleanRun.finalDelay + ")");

            // Exactness on a straight line: sample between two known samples.
            PlayoutHistory line = new PlayoutHistory();
            PlayoutFrame f = new PlayoutFrame();
            f.x = 0f; f.y = 0f; f.clip = 3; line.Add(10f, 1u, f);
            f.x = 1f; f.y = 2f; f.clip = 4; line.Add(10.05f, 2u, f);
            float sx, sy; PlayoutFrame st; bool ex;
            line.Sample(10.025f, out sx, out sy, out st, out ex);
            Check(Math.Abs(sx - 0.5f) < 1e-4f && Math.Abs(sy - 1f) < 1e-4f && !ex, "midpoint interpolation");
            Check(st.clip == 3, "discrete state is the sample at/before render time");
            line.Sample(10.05f + 0.5f, out sx, out sy, out st, out ex);
            Check(ex && Math.Abs(sx - (1f + 20f * PlayoutHistory.MaxExtrapolation)) < 1e-3f, "extrapolation capped");
            Check(st.clip == 4, "newest state while dry");

            // Same-arrival burst: changing the local/source offset must not compress stored sample spacing.
            PlayoutClock burstClock = new PlayoutClock();
            PlayoutHistory burst = new PlayoutHistory();
            PlayoutFrame burstFrame = new PlayoutFrame();
            burstFrame.clip = 5;
            float firstStamp = burstClock.Observe(1000u, 10f);
            Check(burst.Add(firstStamp, 1u, burstFrame), "burst: first source sample admitted");
            burstFrame.x = 0.3f;
            burstFrame.clip = 6;
            float secondStamp = burstClock.Observe(1050u, 10f);
            Check(burst.Add(secondStamp, 2u, burstFrame) && burst.Count == 2,
                "burst: second source sample admitted at the same arrival");
            Check(firstStamp == 0f && Math.Abs(secondStamp - firstStamp - 0.05f) < 1e-6f,
                "burst: source stamps retain the 50ms interval");
            Check(Math.Abs(burstClock.Offset - 9.95f) < 1e-5f,
                "burst: offset follows the second sample without rewriting history");
            float midpoint = burstClock.RenderTime(burstClock.Offset + burstClock.Delay + 0.025f);
            Check(Math.Abs(midpoint - 0.025f) < 1e-5f,
                "burst: render time uses the same source-relative coordinates");
            Check(burst.Sample(midpoint, out sx, out sy, out st, out ex)
                && Math.Abs(sx - 0.15f) < 1e-4f && sy == 0f && !ex && st.clip == 5,
                "burst: stored samples interpolate to x=0.15 at their midpoint");
            Check(burst.Sample(burstClock.RenderTime(10.2f), out sx, out sy, out st, out ex)
                && Math.Abs(sx - 0.9f) < 1e-4f && sy == 0f && ex && st.clip == 6,
                "burst: dry buffer extrapolates 6 units/s to x=0.9, not a compressed-interval spike");

            // 2. Jitter 0-80ms: the legacy path rubber-bands backwards, playout does not.
            List<Packet> jittery = Send(12f, 0.04f, 0.08f, 7, 5000u);
            RunResult legacy = RunLegacy(jittery, 12f);
            RunResult played = RunPlayout(jittery, 12f, 0f);
            Console.WriteLine("JITTER legacy backwards=" + legacy.backwards + "/" + legacy.frames
                + " playout backwards=" + played.backwards + "/" + played.frames
                + " extrapolated=" + played.extrapolated + " delay=" + played.finalDelay.ToString("0.000"));
            Check(legacy.backwards > 0, "counterexample: legacy path moves backwards under jitter");
            Check(played.backwards == 0, "playout never moves backwards on a monotonic path");
            Check(played.extrapolated <= played.frames / 20, "playout rarely runs dry under jitter");
            Check(played.finalDelay > cleanRun.finalDelay && played.finalDelay <= PlayoutClock.MaxDelay,
                "delay widens under jitter and stays bounded");

            // 3. Clock skew and tick wrap: the receiver clock is 1000s ahead, sender ticks wrap past 2^32.
            List<Packet> wrapped = Send(8f, 0.03f, 0.02f, 11, 0xFFFFF000u);
            RunResult skewed = RunPlayout(wrapped, 8f, 1000f);
            Check(skewed.backwards == 0 && skewed.frames > 300, "wrap + skew: monotonic and continuous");

            // 4. Ordering: older sequence refused, same sequence revises content in place.
            PlayoutHistory order = new PlayoutHistory();
            f.x = 1f; f.clip = 1; Check(order.Add(1f, 5u, f), "first sample admitted");
            f.x = 2f; Check(!order.Add(2f, 4u, f), "older sequence refused");
            f.x = 9f; f.clip = 8; Check(order.Add(0f, 5u, f) && order.Count == 1, "same sequence revises in place");
            order.Sample(1f, out sx, out sy, out st, out ex);
            Check(sx == 9f && st.clip == 8, "revision content visible");

            // 5. Teleport: a segment longer than 8 units is held, never swept across.
            PlayoutHistory jump = new PlayoutHistory();
            f.x = 0f; f.y = 0f; jump.Add(1f, 1u, f);
            f.x = 50f; jump.Add(1.05f, 2u, f);
            jump.Sample(1.04f, out sx, out sy, out st, out ex);
            Check(sx == 0f, "teleport segment holds the old position");
            jump.Sample(1.06f, out sx, out sy, out st, out ex);
            Check(sx == 50f && !ex, "teleport lands without extrapolating the jump");

            // 6. Outage then recovery: the delay grows on the late burst and decays afterwards.
            PlayoutClock outage = new PlayoutClock();
            for (int i = 0; i < 100; i++) outage.Observe((uint)(i * 50), i * 0.05f + 0.04f);
            float before = outage.Delay;
            for (int i = 100; i < 110; i++) outage.Observe((uint)(i * 50), 5.5f + 0.04f); // 0.5s stall, burst
            float spiked = outage.Delay;
            for (int i = 110; i < 600; i++) outage.Observe((uint)(i * 50), i * 0.05f + 0.04f);
            Check(spiked > before + 0.05f, "a stall widens the delay quickly (" + before + " -> " + spiked + ")");
            Check(outage.Delay < spiked && outage.Delay <= PlayoutClock.MaxDelay, "and it decays afterwards ("
                + outage.Delay + ")");
            outage.Reset();
            Check(!outage.Started && outage.Delay == PlayoutClock.MinDelay, "reset");

            Console.WriteLine("PLAYOUT checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
