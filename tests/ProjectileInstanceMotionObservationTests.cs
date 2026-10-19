using System;
using System.Collections.Generic;

namespace ProjectileInstanceMotionFixture
{
    // Explicit CLR stand-ins; this suite does not execute Unity physics.
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static float Dot(Vector2 a, Vector2 b) { return a.x * b.x + a.y * b.y; }
        public static float Distance(Vector2 a, Vector2 b)
        {
            Vector2 d = a - b;
            return (float)Math.Sqrt(d.x * d.x + d.y * d.y);
        }
    }

    public static class Mathf
    {
        public static float Min(float a, float b) { return Math.Min(a, b); }
        public static float Max(float a, float b) { return Math.Max(a, b); }
        public static int Max(int a, int b) { return Math.Max(a, b); }
        public static float Abs(float a) { return Math.Abs(a); }
        public static float Sqrt(float a) { return (float)Math.Sqrt(a); }
    }

    public sealed class Bullet
    {
        public float Speed;
        public Vector2 PredictedPosition;
    }
    public sealed class PhysicsEngine
    {
        public static PhysicsEngine Instance = new PhysicsEngine();
        public int PixelsPerUnit = 16;
        public float PixelUnitWidth { get { return 1f / PixelsPerUnit; } }
    }

    public sealed class ObserverResult
    {
        public int checks;
        public readonly List<string> failures = new List<string>();
        public readonly List<string> passed = new List<string>();
        public void Check(bool ok, string name)
        {
            checks++;
            if (ok) passed.Add(name); else failures.Add(name);
        }
    }

    public sealed partial class RealPlayProbe
    {
        /* SOURCE_MEMBERS */

        private static RealPlayProbe CreateObserver()
        {
            PhysicsEngine.Instance = new PhysicsEngine();
            RealPlayProbe p = new RealPlayProbe();
            p.instanceDryMaximumSpeed = 9f;
            p.instanceFirePoint = new Vector2(31f, 46f);
            p.instanceDrySpeeds = new float[256];
            for (int i = 0; i < p.instanceDrySpeeds.Length; i++) p.instanceDrySpeeds[i] = 9f;
            for (int i = 0; i < 2; i++)
            {
                p.instanceFlights.Add(new Vector2(i == 0 ? 0.8f : -0.8f, i == 0 ? 0.6f : -0.6f));
                p.instanceFirstTick.Add(-1);
                p.instanceLastTick.Add(-1);
                p.instancePreviousTick.Add(-1);
                p.instancePreviousPosition.Add(new Vector2());
                p.instancePreviousRigid.Add(new Vector2());
#if OBSERVER_PREDICTION_HISTORY
                p.instancePreviousPredicted.Add(new Vector2());
#endif
                p.instanceSpeedSign.Add(0);
                p.instanceExcursion.Add(0f);
                p.instanceProfileRows.Add(0);
                p.instanceProfileMismatch.Add(0);
                p.instanceTeleports.Add(0);
                p.instanceStallFrames.Add(0);
                p.instanceMaximumStep.Add(0f);
                p.instanceReverseSegments.Add(0);
                p.instanceMinimumSpeed.Add(float.PositiveInfinity);
                p.instanceMaximumSpeed.Add(float.NegativeInfinity);
            }
            return p;
        }

        private void Sample(int index, int tick, Vector2 position, Vector2 rigid, float speed, bool alive)
        {
            SamplePredicted(index, tick, position, rigid, speed, alive, position);
        }

        private void SamplePredicted(int index, int tick, Vector2 position, Vector2 rigid, float speed, bool alive, Vector2 predicted)
        {
            InstanceObserveBulletTick(index, new Bullet { Speed = speed, PredictedPosition = predicted }, tick, position, alive, rigid);
        }

        private void StartSample()
        {
            Sample(0, 1, instanceFirePoint, instanceFirePoint, 9f, true);
        }

        private static Vector2 Offset(float x, float y) { return new Vector2(31f + x, 46f + y); }

        public static ObserverResult Run()
        {
            ObserverResult r = new ObserverResult();
            RealPlayProbe p = CreateObserver();
            for (int i = 0; i < 2; i++)
            {
                float sign = i == 0 ? 1f : -1f;
                // g151 frames 4238..4241, rounded exactly as the retained TSV.
                p.Sample(i, 0, Offset(0f, 0f), Offset(0f, 0f), 9f, true);
                p.SamplePredicted(i, 1, Offset(sign * 0.12f, sign * 0.09f), Offset(0f, 0f), 9f, true, Offset(sign * 0.16574f, sign * 0.12431f));
                p.SamplePredicted(i, 1, Offset(sign * 0.12f, sign * 0.09f), Offset(sign * 0.1875f, sign * 0.125f), 9f, true, Offset(sign * 0.21302f, sign * 0.15977f));
                p.SamplePredicted(i, 2, Offset(sign * 0.24f, sign * 0.18f), Offset(sign * 0.1875f, sign * 0.1875f), 9f, true, Offset(sign * 0.31683f, sign * 0.23762f));
                r.Check(p.instanceTeleports[i] == 0, "g151-mirror-" + i + "-quantized-prediction-following");
                r.Check(p.instanceProfileRows[i] == 4 && p.instanceProfileMismatch[i] == 0, "g151-mirror-" + i + "-profile");
                r.Check(p.instanceFirstTick[i] == 0 && p.instanceLastTick[i] == 2, "g151-mirror-" + i + "-tick-range");
                r.Check(p.instanceReverseSegments[i] == 0, "g151-mirror-" + i + "-no-fake-reversal");
            }
            r.Check(p.instancePreviousRigid[0].x > 31f && p.instancePreviousRigid[1].x < 31f, "ordinals-keep-separate-history");

            foreach (int ppu in new int[] { 8, 16, 32 })
            {
                p = CreateObserver();
                PhysicsEngine.Instance.PixelsPerUnit = ppu;
                p.StartSample();
                float component = 0.5f / ppu;
                p.SamplePredicted(0, 1, Offset(0f, 0f), Offset(0.1f + component, 0.1f + component),
                    9f, true, Offset(0.1f, 0.1f));
                r.Check(p.instanceTeleports[0] == 0, "ppu-" + ppu + "-half-pixel-per-axis");

                p = CreateObserver();
                PhysicsEngine.Instance.PixelsPerUnit = ppu;
                p.StartSample();
                p.SamplePredicted(0, 1, Offset(0f, 0f), Offset(0.1f + component + 0.004f, 0.1f + component + 0.004f),
                    9f, true, Offset(0.1f, 0.1f));
                r.Check(p.instanceTeleports[0] == 1, "ppu-" + ppu + "-off-prediction-rejected");
            }

            p = CreateObserver();
            p.StartSample();
            p.Sample(0, 1, Offset(0.21f, 0f), Offset(0f, 0f), 9f, true);
            r.Check(p.instanceTeleports[0] == 1, "script-margin-not-widened-with-rigidbody");

            p = CreateObserver();
            p.StartSample();
            p.Sample(0, 1, Offset(0f, 0f), Offset(0.3f, 0f), 9f, true);
            r.Check(p.instanceTeleports[0] == 1, "rigid-only-teleport-rejected");
            p.Sample(0, 1, Offset(0f, 0f), Offset(0f, 0f), 9f, true);
            r.Check(p.instanceTeleports[0] == 1, "return-to-prediction-does-not-add-candidate");

            p = CreateObserver();
            p.StartSample();
            p.Sample(0, 1, Offset(1f, 0f), Offset(1f, 0f), 9f, true);
            r.Check(p.instanceTeleports[0] == 1, "two-components-one-candidate");

            p = CreateObserver();
            p.StartSample();
            p.Sample(0, 4, Offset(0.6f, 0f), Offset(0.625f, 0f), 9f, true);
            r.Check(p.instanceTeleports[0] == 0 && p.instancePreviousTick[0] == 4, "multiple-ticks-allow-native-speed");
            p.Sample(0, 4, Offset(0.81f, 0f), Offset(0.625f, 0f), 9f, true);
            r.Check(p.instanceTeleports[0] == 1, "same-tick-after-gap-still-rejects-jump");

            p = CreateObserver();
            p.StartSample();
            p.Sample(0, 4, Offset(0f, 0f), Offset(0.70f, 0f), 9f, true);
            r.Check(p.instanceTeleports[0] == 1, "multiple-ticks-excess-rigid-jump-rejected");

            p = CreateObserver();
            float[] speeds = { 9f, 0f, -2f, 0f, -2f, 9f, -2f };
            float[] positions = { 0f, 0.1f, 0.08f, 0.08f, 0.06f, 0.12f, 0.09f };
            for (int i = 0; i < speeds.Length; i++)
            {
                p.instanceDrySpeeds[i] = speeds[i];
                p.Sample(0, i, Offset(positions[i], 0f), Offset(positions[i], 0f), speeds[i], true);
            }
            r.Check(p.instanceReverseSegments[0] == 2, "true-reversals-retained-across-zero-speed");
            r.Check(p.instanceTeleports[0] == 0, "normal-reversal-not-a-teleport");
            r.Check(p.instanceMinimumSpeed[0] == -2f && p.instanceMaximumSpeed[0] == 9f, "signed-speed-extrema-retained");
            r.Check(p.instanceProfileRows[0] == speeds.Length && p.instanceProfileMismatch[0] == 0, "full-reversal-profile-compared");

            p = CreateObserver();
            p.StartSample();
            p.Sample(0, 2, Offset(0f, 0f), Offset(100f, 100f), 9f, false);
            r.Check(p.instanceTeleports[0] == 0 && p.instancePreviousRigid[0].x == 31f, "destroyed-rigid-not-read-or-saved");
            p.Sample(0, 2, Offset(0.21f, 0f), Offset(100f, 100f), 9f, false);
            r.Check(p.instanceTeleports[0] == 1, "destroyed-script-jump-still-rejected");

            p = CreateObserver();
            p.StartSample();
            p.Sample(0, 2, Offset(0f, 0f), Offset(0f, 0f), 8.5f, true);
            r.Check(p.instanceProfileMismatch[0] == 1, "wrong-speed-profile-rejected");
            p.instanceDrySpeeds = new float[1];
            p.Sample(0, 3, Offset(0f, 0f), Offset(0f, 0f), 9f, true);
            r.Check(p.instanceProfileMismatch[0] == 2, "out-of-range-profile-rejected");
            p.instanceDrySpeeds = null;
            p.Sample(0, 4, Offset(0f, 0f), Offset(0f, 0f), 9f, true);
            r.Check(p.instanceProfileMismatch[0] == 3, "missing-profile-rejected");

            p = CreateObserver();
            p.StartSample();
            p.SamplePredicted(0, 1, Offset(0f, 0f), Offset(0.3f, 0f), 9f, true, Offset(0.3f, 0f));
            r.Check(p.instanceTeleports[0] == 1, "prediction-over-one-script-tick-rejected");

            p = CreateObserver();
            p.StartSample();
            p.SamplePredicted(0, 1, Offset(0f, 0f), Offset(0.04f, 0f), 9f, true, Offset(0f, 0f));
            r.Check(p.instanceTeleports[0] == 1, "small-rigid-offset-not-hidden-by-speed-budget");

            foreach (int ppu in new int[] { 0, -1 })
            {
                p = CreateObserver();
                p.StartSample();
                PhysicsEngine.Instance.PixelsPerUnit = ppu;
                bool rejected = false;
                try { p.Sample(0, 1, Offset(0f, 0f), Offset(0.3f, 0f), 9f, true); }
                catch (InvalidOperationException) { rejected = true; }
                r.Check(rejected, "invalid-ppu-" + ppu + "-fails-observation");
            }
            // g202 (#36): the engine's own hit pause freezes the script tick, the script position and the
            // visible rigidbody together. Measured on the red shotgun entry: the middle shot of the volley
            // hit the player, and the four survivors then stayed at tick 56 with an identical position for
            // 18 consecutive samples, while their rigidbodies sat ~1.6 px behind the frozen prediction. The
            // old rule ("the rigid is neither at the previous nor at the current prediction") fired once per
            // paused sample, i.e. 18 teleports per bullet. A paused sample is not a jump, and both outcomes
            // are published separately now.
            p = CreateObserver();
            p.SamplePredicted(0, 5, Offset(0f, 0f), Offset(0f, 0f), 9f, true, Offset(0f, 0.0625f));
            p.SamplePredicted(0, 5, Offset(0f, 0f), Offset(0f, 0.0625f), 9f, true, Offset(0f, 0.15f));
            r.Check(p.instanceTeleports[0] == 0 && p.instanceStallFrames[0] == 0,
                "g202-frame-before-the-pause-is-not-a-jump");
            for (int i = 0; i < 3; i++)
                p.SamplePredicted(0, 5, Offset(0f, 0f), Offset(0f, 0.0625f), 9f, true, Offset(0f, 0.15f));
            r.Check(p.instanceTeleports[0] == 0, "g202-paused-frames-are-not-teleports");
            r.Check(p.instanceStallFrames[0] == 3, "g202-paused-frames-are-published-as-stalls");
            r.Check(p.instanceMaximumStep[0] == 0f, "g202-paused-frames-publish-no-step");
            // Negative control for the same rule: a rigidbody that really moves while the tick and the
            // script position are frozen is still judged, and still fails.
            p.SamplePredicted(0, 5, Offset(0f, 0f), Offset(0.3f, 0.0625f), 9f, true, Offset(0f, 0.15f));
            r.Check(p.instanceTeleports[0] == 1, "g202-rigid-move-during-a-paused-tick-still-rejected");
            r.Check(p.instanceStallFrames[0] == 3, "g202-rigid-move-is-not-counted-as-a-stall");
            // g203 (#36): the first moving sample after the engine's own hit pause. Measured on the red
            // shotgun entry (frames 2799-2803): tick 56 is frozen with the script position and the visible
            // rigidbody parked, then tick 57 advances one tick while the rigidbody is still exactly where
            // the pause left it. The old rule treated that recovery sample as a rigid jump because the
            // body was neither at the previous nor at the current prediction; a body that did not move
            // cannot be a jump. The dry speed is the entry's own 5, so the per-tick bound is the real one.
            p = CreateObserver();
            p.instanceDryMaximumSpeed = 5f;
            for (int i = 0; i < p.instanceDrySpeeds.Length; i++) p.instanceDrySpeeds[i] = 5f;
            p.SamplePredicted(0, 56, new Vector2(29.92537f, 50.54120f), new Vector2(29.93750f, 50.50000f),
                5f, true, new Vector2(29.91402f, 50.58914f));
            for (int i = 0; i < 2; i++)
                p.SamplePredicted(0, 56, new Vector2(29.92537f, 50.54120f), new Vector2(29.93750f, 50.50000f),
                    5f, true, new Vector2(29.91402f, 50.58914f));
            r.Check(p.instanceTeleports[0] == 0 && p.instanceStallFrames[0] == 2,
                "g203-paused-window-publishes-stalls-not-teleports");
            p.SamplePredicted(0, 57, new Vector2(29.90618f, 50.62229f), new Vector2(29.93750f, 50.50000f),
                5f, true, new Vector2(29.90441f, 50.62976f));
            r.Check(p.instanceTeleports[0] == 0, "g203-first-move-after-pause-is-not-a-rigid-jump");
            r.Check(p.instanceStallFrames[0] == 2, "g203-recovery-sample-is-not-a-stall");
            // Negative control: the same parked rigidbody with a script displacement past the per-tick
            // bound is still a real jump and must still be counted.
            p.SamplePredicted(0, 58, new Vector2(30.20618f, 50.62229f), new Vector2(29.93750f, 50.50000f),
                5f, true, new Vector2(30.20618f, 50.62229f));
            r.Check(p.instanceTeleports[0] == 1, "g203-script-jump-after-pause-still-rejected");

            p = CreateObserver();
            p.StartSample();
            PhysicsEngine.Instance = null;
            bool missingPhysicsRejected = false;
            try { p.Sample(0, 1, Offset(0f, 0f), Offset(0.3f, 0f), 9f, true); }
            catch (InvalidOperationException) { missingPhysicsRejected = true; }
            r.Check(missingPhysicsRejected, "missing-physics-fails-observation");
            PhysicsEngine.Instance = new PhysicsEngine();
            return r;
        }

        public static RealPlayProbe CreateReplay() { return CreateObserver(); }

        public void Replay(int index, int tick, float speed, float x, float y, float px, float py, float rx, float ry)
        {
            SamplePredicted(index, tick, new Vector2(x, y), new Vector2(rx, ry), speed, true, new Vector2(px, py));
        }

        public int ReplayTeleports(int index) { return instanceTeleports[index]; }
    }
}
