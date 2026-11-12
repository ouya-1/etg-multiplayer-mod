using System;

namespace EtgMultiplayer
{
    // The runner adds the candidate Session's verbatim FeedPlayout method to this partial class.
    // This is the admitted-pose boundary, not a Unity/SDK packet-dispatch simulation: the real
    // RemotePoseGate/Watermark and both real histories are compiled, with only Peer/Vector3 shells.
    public static partial class PlayoutIngress
    {
        public struct Vector3
        {
            public float x, y, z;
            public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        }

        public struct Vector2 { public float x, y; }

        public sealed class Peer
        {
            public ushort remoteGunId, remoteGunAngle;
            public Vector2 remoteGunOffset;
            public readonly PositionSampleHistory history = new PositionSampleHistory();
            public readonly PlayoutHistory playoutHistory = new PlayoutHistory();
            public readonly PlayoutClock playoutClock = new PlayoutClock();
            public readonly RemotePoseGate poseGate = new RemotePoseGate();
            public readonly WireSessionKey session = new WireSessionKey(
                new Guid("84100000-0000-0000-0000-000000000001"), 1u);
            public const uint Binding = 841u;

            public Peer() { Reset(); }
            public void Reset()
            {
                history.Clear();
                playoutHistory.Clear();
                playoutClock.Reset();
                poseGate.Watermark.Reset("test-stream-start", WireProtocol.OriginKey(Binding), session);
            }
        }

        public static PoseAcceptResult Apply(Peer peer, uint seq, uint tick, float arrival, float x)
        {
            byte[] data = new byte[32];
            data[7] = 1;
            data[20] = (byte)(seq % 16u);
            data[21] = 128;
            Array.Copy(BitConverter.GetBytes(x), 0, data, 8, 4);
            Array.Copy(BitConverter.GetBytes((ushort)2), 0, data, 22, 2);
            Array.Copy(BitConverter.GetBytes(seq), 0, data, 24, 4);
            Array.Copy(BitConverter.GetBytes(tick), 0, data, 28, 4);
            float historyStamp;
            // seq is a distinct payload marker for these new samples, not an identity/hash receipt.
            PoseAcceptResult accepted = peer.poseGate.Ingest(peer.session,
                WireProtocol.OriginKey(Peer.Binding), Peer.Binding, Peer.Binding,
                seq, tick, true, seq, 2, arrival, out historyStamp);
            if (!accepted.Accepted) return accepted;
            if (accepted.Discontinuity)
            {
                peer.history.Clear();
                peer.playoutHistory.Clear();
                peer.playoutClock.Reset();
            }
            peer.history.Add(x, 0f, historyStamp, seq);
            FeedPlayout(peer, data, new Vector3(x, 0f, 0f), seq, tick, arrival, accepted.SameSampleRevision);
            return accepted;
        }
    }

    public static class PlayoutMonotonicTests
    {
        private static int checks, failures;
        private static void Check(bool ok, string label)
        {
            checks++;
            if (!ok) { failures++; Console.WriteLine("FAIL " + label); }
        }

        private sealed class View
        {
            public bool hasPrevious, extrapolated;
            public float time, x;
        }

        private static void Deliver(PlayoutIngress.Peer peer, uint seq, uint tickBase, int sourceMs,
            float arrival, string label)
        {
            PoseAcceptResult accepted = PlayoutIngress.Apply(peer, seq,
                unchecked(tickBase + (uint)sourceMs), arrival, sourceMs * 0.006f);
            Check(accepted.Accepted && !accepted.SameSampleRevision, label + ": real gate admits new pose");
        }

        private static void Query(PlayoutIngress.Peer peer, float now, View view, string label)
        {
            float previousTime = view.time, previousX = view.x;
            bool hadPrevious = view.hasPrevious;
            for (int i = 0; i < 3; i++)
            {
                float time = peer.playoutClock.RenderTime(now);
                if (i == 0)
                {
                    Check(!hadPrevious || time >= previousTime, label + ": render time nondecreasing");
                    view.time = time;
                }
                else Check(time == view.time, label + ": same-frame query " + i + " is stable");
                float x, y; PlayoutFrame state; bool extrapolated;
                bool sampled = peer.playoutHistory.Sample(time, out x, out y, out state, out extrapolated);
                Check(sampled && y == 0f && state.clip == 1, label + ": query " + i + " samples real history");
                Check(!hadPrevious || x >= previousX - 0.0001f,
                    label + ": query " + i + " straight-line position nondecreasing");
                if (i == 0) { view.x = x; view.extrapolated = extrapolated; }
                else Check(x == view.x && extrapolated == view.extrapolated,
                    label + ": same-frame sample " + i + " is stable");
            }
            view.hasPrevious = true;
        }

        private static void ExactCounterexample(uint tickBase, string label)
        {
            PlayoutIngress.Peer peer = new PlayoutIngress.Peer();
            View view = new View();
            uint seq = 1u;
            Deliver(peer, seq++, tickBase, 0, 0.04f, label);
            Query(peer, 0.04f, view, label);
            // No private-field pinning: one initial 30ms step, then 106 normal 50ms steps.
            // This converges naturally to interval=50ms, offset=40ms, delay=65ms, lastSource=5.33.
            for (int i = 0; i <= 106; i++)
            {
                int ms = 30 + i * 50;
                float arrival = ms * 0.001f + 0.04f;
                Deliver(peer, seq++, tickBase, ms, arrival, label);
                Query(peer, arrival, view, label);
            }
            Check(Math.Abs(peer.playoutClock.Offset - 0.04f) < 0.00001f
                && Math.Abs(peer.playoutClock.Delay - 0.065f) < 0.00001f
                && Math.Abs(peer.playoutClock.SourceInterval - 0.05f) < 0.00001f,
                label + ": normal seed reaches the confirmed clock state");
            float local = 5.54f;
            Query(peer, local - 1f / 60f, view, label + " previous-frame");
            float beforeTime = view.time, beforeX = view.x;
            Check(view.extrapolated && Math.Abs(beforeX - beforeTime * 6f) < 0.0001f,
                label + ": previous frame extrapolates below the 100ms cap");
            float beforeDelay = peer.playoutClock.Delay;
            ulong beforeApplied = peer.poseGate.Watermark.AppliedSamples;
            // Pump processes both admissions before the next rendered frame. Do not query between them.
            Deliver(peer, seq++, tickBase, 5380, local, label + " burst-first");
            float firstDelay = peer.playoutClock.Delay, firstLate = peer.playoutClock.Lateness;
            Deliver(peer, seq++, tickBase, 5430, local, label + " burst-second");
            float target = local - peer.playoutClock.Delay - peer.playoutClock.Offset;
            Check(peer.poseGate.Watermark.AppliedSamples == beforeApplied + 2UL,
                label + ": watermark accepts both same-floor increasing poses");
            Check(Math.Abs(firstDelay - 0.074f) < 0.00003f
                && Math.Abs(peer.playoutClock.Delay - 0.0833f) < 0.00003f
                && Math.Abs(firstLate - 0.036f) < 0.00003f
                && Math.Abs(peer.playoutClock.Lateness - 0.0462f) < 0.00003f,
                label + ": real FeedPlayout reproduces both delay rises");
            Check(target < beforeTime - 0.0015f, label + ": regression stimulus targets an earlier source time");
            Query(peer, local, view, label + " burst-frame");
            Check(view.time == beforeTime && Math.Abs(view.x - beforeX) < 0.0001f && !view.extrapolated,
                label + ": cursor holds while history switches from extrapolation to interpolation");
            Console.WriteLine(label + " beforeTime=" + beforeTime.ToString("R") + " target=" + target.ToString("R")
                + " actual=" + view.time.ToString("R") + " x=" + beforeX.ToString("R") + "->" + view.x.ToString("R")
                + " delay=" + beforeDelay.ToString("R") + "->" + firstDelay.ToString("R") + "->"
                + peer.playoutClock.Delay.ToString("R") + " applied=" + peer.poseGate.Watermark.AppliedSamples);
            Query(peer, local + 1f / 60f, view, label + " catchup");
            Check(view.time > beforeTime && Math.Abs(view.time -
                (local + 1f / 60f - peer.playoutClock.Offset - peer.playoutClock.Delay)) < 0.00001f,
                label + ": target catches up and the held cursor resumes");
            if (tickBase > 0xFFFF0000u)
                Check(peer.poseGate.Watermark.SourceMs > uint.MaxValue, label + ": real watermark unwraps source ticks");
        }

        private static void LongBurst(int seed)
        {
            string label = "LONG seed=" + seed;
            Random random = new Random(seed);
            PlayoutIngress.Peer peer = new PlayoutIngress.Peer();
            View view = new View();
            uint seq = 1u;
            for (int i = 0; i < 100; i++)
            {
                float arrival = i * 0.05f + 0.04f;
                Deliver(peer, seq++, 3000u, i * 50, arrival, label);
                Query(peer, arrival, view, label);
            }
            int length = 20 + random.Next(21); // includes history-capacity turnover during the burst
            float burstNow = (99 + length) * 0.05f + 0.04f + (float)random.NextDouble() * 0.015f;
            Query(peer, burstNow - 1f / 60f, view, label + " previous-frame");
            int held = 0;
            for (int i = 100; i < 100 + length; i++)
            {
                float previous = view.time;
                Deliver(peer, seq++, 3000u, i * 50, burstNow, label);
                Query(peer, burstNow, view, label + " burst");
                if (view.time == previous) held++;
            }
            float afterBurst = view.time;
            int next = 100 + length;
            for (int frame = 1; frame <= 180; frame++)
            {
                float now = burstNow + frame / 60f;
                while (next * 0.05f + 0.04f <= now)
                {
                    Deliver(peer, seq++, 3000u, next * 50, now, label + " recovery");
                    next++;
                }
                Query(peer, now, view, label + " recovery");
            }
            float finalTarget = burstNow + 3f - peer.playoutClock.Offset - peer.playoutClock.Delay;
            Check(held > 0, label + ": delay growth is consumed by holding");
            Check(view.time > afterBurst + 2f && Math.Abs(view.time - finalTarget) < 0.00001f,
                label + ": long burst recovers to the target, not a permanent freeze");
            Console.WriteLine(label + " length=" + length + " held=" + held + " finalTime=" + view.time.ToString("R")
                + " target=" + finalTarget.ToString("R") + " delay=" + peer.playoutClock.Delay.ToString("R"));
        }

        private static void ResetAndNegativeStart()
        {
            PlayoutIngress.Peer peer = new PlayoutIngress.Peer();
            peer.playoutClock.RenderTime(100f); // an unstarted diagnostic must not seed the cursor
            View view = new View();
            Deliver(peer, 1u, 1000u, 0, 0.01f, "START");
            Query(peer, 0.01f, view, "START");
            Check(Math.Abs(view.time + PlayoutClock.MinDelay) < 0.00001f && view.time < 0f,
                "START: first relative source time is negative, not clamped to zero or the diagnostic");
            for (int i = 1; i <= 120; i++)
            {
                float arrival = 0.01f + i * 0.05f;
                Deliver(peer, (uint)i + 1u, 1000u, i * 50, arrival, "RESET seed");
                Query(peer, arrival, view, "RESET seed");
            }
            Check(view.time > 5f, "RESET: old stream has a high cursor");
            peer.Reset();
            Check(!peer.playoutClock.Started && peer.playoutHistory.Count == 0
                && peer.playoutClock.Delay == PlayoutClock.MinDelay, "RESET: stream state cleared");
            peer.playoutClock.RenderTime(100f);
            view = new View();
            Deliver(peer, 1u, 200u, 0, 0.01f, "RESET low-clock");
            Query(peer, 0.01f, view, "RESET low-clock");
            Check(Math.Abs(view.time + PlayoutClock.MinDelay) < 0.00001f && view.time < 0f,
                "RESET: new low local clock starts at its negative source-relative target");
            Deliver(peer, 2u, 200u, 50, 0.06f, "RESET low-clock");
            Query(peer, 0.06f, view, "RESET low-clock");
        }

        public static int Main()
        {
            ExactCounterexample(1000u, "EXACT");
            ExactCounterexample(0xFFFFF000u, "WRAP");
            LongBurst(1);
            LongBurst(7);
            LongBurst(41);
            ResetAndNegativeStart();
            Console.WriteLine("PLAYOUT_MONOTONIC checks=" + checks + " failures=" + failures);
            Console.WriteLine("UNCHANGED PlayoutTests.Main BEGIN");
            int originalExit = PlayoutTests.Main();
            Console.WriteLine("UNCHANGED PlayoutTests.Main END exit=" + originalExit);
            return failures == 0 && originalExit == 0 ? 0 : 1;
        }
    }
}
