using System;
using System.Globalization;
using System.IO;
using EtgMultiplayer;

public static class PoseTimelineReplay
{
    private static int failures;
    private static void Check(bool value, string name)
    {
        Console.WriteLine((value ? "PASS " : "FAIL ") + name);
        if (!value) failures++;
    }
    private static void Replay(string directory, string scenario, Func<int, double> arrival, uint firstTick)
    {
        RemotePoseWatermark watermark = new RemotePoseWatermark();
        PositionSampleHistory history = new PositionSampleHistory();
        float lastStamp = -1f, peakLead = 0f, endLead = 0f, peakVelocity = 0f;
        double squaredError = 0;
        int observations = 0;
        using (StreamWriter trace = new StreamWriter(Path.Combine(directory, scenario + ".tsv")))
        {
            trace.WriteLine("sample\tsourceSeconds\tarrivalSeconds\trenderSeconds\tleadMs\tvelocity\tprediction\ttruth");
            for (int i = 0; i < 201; i++)
            {
                float now = (float)arrival(i);
                uint tick = unchecked(firstTick + (uint)(i * 50));
                float stamp = watermark.NextRenderTime(tick, true, now);
                if (i > 0 && stamp <= lastStamp) failures++;
                lastStamp = stamp;
                history.Add(i * 0.3f, 0f, stamp, (uint)i);
                float x, y, vx, vy;
                // Inspect halfway to the next regular frame at a known constant 6 units/s.
                float observation = now + 0.016f;
                history.TrySample(observation, out x, out y, out vx, out vy);
                float truth = (observation - 0.02f) * 6f;
                endLead = (stamp - now) * 1000f;
                peakLead = Math.Max(peakLead, endLead);
                peakVelocity = Math.Max(peakVelocity, Math.Abs(vx));
                if (i >= 60) { squaredError += (x - truth) * (x - truth); observations++; }
                trace.WriteLine(string.Join("\t", new string[] {
                    i.ToString(), (i * .05).ToString("R", CultureInfo.InvariantCulture),
                    now.ToString("R", CultureInfo.InvariantCulture), stamp.ToString("R", CultureInfo.InvariantCulture),
                    endLead.ToString("R", CultureInfo.InvariantCulture), vx.ToString("R", CultureInfo.InvariantCulture),
                    x.ToString("R", CultureInfo.InvariantCulture), truth.ToString("R", CultureInfo.InvariantCulture) }));
            }
        }
        Check(!float.IsNaN(peakVelocity) && peakVelocity < 7f, scenario + " finite bounded velocity");
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
            "TIMELINE scenario={0} peakLeadMs={1:F3} endLeadMs={2:F3} peakVelocity={3:F4} recoveryRmse={4:F6}",
            scenario, peakLead, endLead, peakVelocity, Math.Sqrt(squaredError / observations)));
    }
    private static float Motion(float time)
    {
        if (time < 4f) return time * 6f;
        if (time < 6f) return 24f - (time - 4f) * 6f;
        return 12f;
    }
    private static void CompareFrames(string directory, string scenario, Func<int, double> arrival,
        Func<int, bool> delivered = null, Func<float, float> motion = null)
    {
        if (motion == null) motion = Motion;
        RemotePoseWatermark watermark = new RemotePoseWatermark();
        PositionSampleHistory history = new PositionSampleHistory();
        float lastArrival = 0, stamp = 0, legacyGhost = 0, candidateGhost = 0;
        float legacyStopError = 0, candidateStopError = 0;
        float lastPosition = 0, maxCandidateExtrapolation = 0;
        double legacySum = 0, candidateSum = 0;
        int sample = 0, count = 0;
        using (StreamWriter trace = new StreamWriter(Path.Combine(directory, scenario + "-frames.tsv")))
        {
            trace.WriteLine("seconds\ttruth\tlegacyGhost\tarrivalAgeCandidateGhost\tlegacyTarget\tcandidateTarget");
            for (int frame = 0; frame <= 600; frame++)
            {
                float now = frame / 60f;
                while (sample <= 200 && arrival(sample) <= now)
                {
                    if (delivered != null && !delivered(sample)) { sample++; continue; }
                    lastArrival = now;
                    stamp = watermark.NextRenderTime(1000u + (uint)(sample * 50), true, now);
                    lastPosition = motion(sample * .05f);
                    history.Add(lastPosition, 0, stamp, (uint)sample);
                    sample++;
                }
                float legacy, candidate, unused, vx, vy;
                history.TrySample(now, out legacy, out unused, out vx, out vy);
                // Candidate evaluation only: preserve source-derived segment spacing,
                // use the age of the last applied sample to drive bounded extrapolation.
                history.TrySampleFromAge(now - lastArrival, out candidate, out unused, out vx, out vy);
                maxCandidateExtrapolation = Math.Max(maxCandidateExtrapolation, Math.Abs(candidate - lastPosition));
                float gain = (float)(1 - Math.Exp(-20.0 / 60.0));
                legacyGhost = Math.Abs(legacy - legacyGhost) > 8f ? legacy : legacyGhost + gain * (legacy - legacyGhost);
                candidateGhost = Math.Abs(candidate - candidateGhost) > 8f ? candidate : candidateGhost + gain * (candidate - candidateGhost);
                float truth = motion(now);
                if (now >= 3)
                {
                    legacySum += (legacyGhost - truth) * (legacyGhost - truth);
                    candidateSum += (candidateGhost - truth) * (candidateGhost - truth);
                    count++;
                }
                if (now >= 6)
                {
                    legacyStopError = Math.Max(legacyStopError, Math.Abs(legacyGhost - truth));
                    candidateStopError = Math.Max(candidateStopError, Math.Abs(candidateGhost - truth));
                }
                trace.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0:R}\t{1:R}\t{2:R}\t{3:R}\t{4:R}\t{5:R}",
                    now, truth, legacyGhost, candidateGhost, legacy, candidate));
            }
        }
        Check(!double.IsNaN(legacySum) && !double.IsNaN(candidateSum), scenario + " finite frame comparison");
        Check(maxCandidateExtrapolation <= 6f * .25f + .0001f,
            scenario + " candidate extrapolation remains within speed times horizon");
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
            "COMPARISON scenario={0} legacyRmse={1:F6} candidateRmse={2:F6} legacyStopError={3:F6} candidateStopError={4:F6} maxCandidateExtrapolation={5:F6}",
            scenario, Math.Sqrt(legacySum / count), Math.Sqrt(candidateSum / count), legacyStopError, candidateStopError,
            maxCandidateExtrapolation));
    }
    public static int Main(string[] args)
    {
        string directory = args[0];
        Replay(directory, "regular", i => i * .05 + .02, 1000u);
        Replay(directory, "burst400ms", i => i >= 20 && i <= 28 ? 1.42 : i * .05 + .02, 1000u);
        Replay(directory, "alternatingJitter", i => i * .05 + .02 + (i % 2 == 0 ? .025 : 0), 1000u);
        Replay(directory, "sourceWrap", i => i * .05 + .02, 0xFFFFFF00u);
        CompareFrames(directory, "regular", i => i * .05 + .02);
        CompareFrames(directory, "burst400ms", i => i >= 20 && i <= 28 ? 1.42 : i * .05 + .02);
        CompareFrames(directory, "alternatingJitter", i => i * .05 + .02 + (i % 2 == 0 ? .025 : 0));
        CompareFrames(directory, "lossEveryFifth", i => i * .05 + .02, i => i % 5 != 4);
        CompareFrames(directory, "turnGap750ms", i => i * .05 + .02, i => i < 80 || i >= 95);
        CompareFrames(directory, "stopGap750ms", i => i * .05 + .02, i => i < 120 || i >= 135);
        CompareFrames(directory, "burstThenWarp20", i => i >= 20 && i <= 28 ? 1.42 : i * .05 + .02,
            null, t => Motion(t) + (t >= 4f ? 20f : 0f));
        CompareFrames(directory, "burstThenWarp7", i => i >= 20 && i <= 28 ? 1.42 : i * .05 + .02,
            null, t => Motion(t) + (t >= 4f ? 7f : 0f));
        CompareFrames(directory, "burstThenWarp4Loss", i => i >= 20 && i <= 28 ? 1.42 : i * .05 + .02,
            i => i <= 80 || i >= 88, t => Motion(t) + (t >= 4f ? 4f : 0f));
        Console.WriteLine("POSE_TIMELINE failures=" + failures + " scope=synthetic-actual-source-not-network");
        return failures == 0 ? 0 : 1;
    }
}
