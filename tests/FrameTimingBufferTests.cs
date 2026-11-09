using System;
using System.Globalization;
using System.IO;

namespace UnityEngine
{
    public static class Time
    {
        public static float realtimeSinceStartup;
        public static int frameCount;
    }
}

public sealed class GameManager
{
    public static bool HasInstance = true;
    public static GameManager Instance = new GameManager();
    public bool IsLoadingLevel;
}

public static class RealPlayRecoveryTrace
{
    public static bool On;
    public static int calls;
    public static void MarkLate(int frame, bool loading) { calls++; }
}

public sealed partial class RealPlayProbe
{
    private StreamWriter frameTiming;
    private bool frameTimingEnabled = true, ProjectileCaseMode, lightRecording = true;
    private int frameTimingRows, frameTimingFirstFrame = -1, frameTimingLastFrame = -1, frameTimingWrittenRows;
    private long previousFrameTick;
    private string probeClockIso, probeClockText;
    private int clockSamples, spikeSamples;

    private void SampleProbeClock(DateTimeOffset now)
    {
        clockSamples++;
        probeClockIso = now.ToString("o", CultureInfo.InvariantCulture);
        probeClockText = now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
    }

    private static long ProbeHeapSize() { return 427000000; }
    private void ObserveFrameSpike(double frameMs, int gc0, int gc1, int gc2, long heapBytes) { spikeSamples++; }
    private void ObserveHeapSpike(long heapBytes, double frameMs) { spikeSamples++; }

    private static int checks;
    private static void Require(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException(name);
        checks++;
    }

    private static RealPlayProbe Create(bool buffered, int count, MemoryStream output)
    {
        return new RealPlayProbe {
            frameTiming = new StreamWriter(output), pairFrameTimingBuffered = buffered,
            pairFrameTimingSamples = new FrameTimingSample[count], pairFrameTimingFirstFrame = 101,
            previousFrameTick = 100000
        };
    }

    private static string Lines(RealPlayProbe probe, MemoryStream output)
    {
        probe.frameTiming.Flush();
        return System.Text.Encoding.UTF8.GetString(output.ToArray());
    }

    private static FrameTimingSample Sample(int frame)
    {
        return new FrameTimingSample {
            seconds = frame / 60f, deltaMs = frame == 221 ? 96.125 : 16.667,
            wallClock = new DateTimeOffset(2026, 11, 8, 4, 5, 6, TimeSpan.FromHours(8)).AddMilliseconds(frame),
            frame = frame, loading = frame == 222, gc0 = 3, gc1 = 4, gc2 = 5,
            heapBytes = 345678912, heapSizeBytes = 448090112
        };
    }

    public static int Main()
    {
        foreach (int count in new int[] { 3120, 12120 })
        {
            using (MemoryStream immediateBytes = new MemoryStream())
            using (MemoryStream bufferedBytes = new MemoryStream())
            {
                RealPlayProbe immediate = Create(false, count, immediateBytes);
                RealPlayProbe buffered = Create(true, count, bufferedBytes);
                for (int index = 0; index < count; index++)
                {
                    FrameTimingSample sample = Sample(101 + index);
                    immediate.pairFrameTimingSamples[index] = sample;
                    buffered.pairFrameTimingSamples[index] = sample;
                    immediate.pairFrameTimingCount++;
                    buffered.pairFrameTimingCount++;
                    immediate.WriteFrameTimingSample(sample, sample.wallClock.ToString("o", CultureInfo.InvariantCulture),
                        sample.wallClock.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture));
                }
                Require(Lines(buffered, bufferedBytes).Length == 0, "no row serialized before flush");
                buffered.FlushFrameTimingBuffer();
                Require(Lines(immediate, immediateBytes) == Lines(buffered, bufferedBytes), "all columns match immediate output");
                Require(buffered.frameTimingWrittenRows == count && buffered.pairFrameTimingFlushedCount == count,
                    "full registered window exported");
                buffered.FlushFrameTimingBuffer();
                Require(buffered.frameTimingWrittenRows == count, "second close does not duplicate rows");
                immediate.FlushFrameTimingBuffer();
                Require(immediate.frameTimingWrittenRows == count, "immediate close does not duplicate rows");
                immediate.frameTiming.Dispose();
                buffered.frameTiming.Dispose();
            }
        }
        using (MemoryStream bytes = new MemoryStream())
        {
            RealPlayProbe partial = Create(true, 3120, bytes);
            RealPlayRecoveryTrace.On = true;
            for (int index = 0; index < 19; index++)
            {
                UnityEngine.Time.frameCount = 101 + index;
                UnityEngine.Time.realtimeSinceStartup = 2f + index / 60f;
                partial.RecordFrameTiming(100000 + (index + 1) * 20000, 7);
            }
            Require(partial.pairFrameTimingCount == 19 && partial.frameTimingRows == 19, "partial sample count");
            Require(partial.frameTimingFirstFrame == 101 && partial.frameTimingLastFrame == 119, "partial boundaries");
            Require(partial.clockSamples == 0 && partial.frameTimingWrittenRows == 0, "buffer skips text clock and writer");
            Require(RealPlayRecoveryTrace.calls == 19, "recovery mark is preserved");
            Require(partial.pairFrameTimingSamples[0].gc0 == 7 && partial.pairFrameTimingSamples[0].heapSizeBytes == 427000000
                && partial.pairFrameTimingSamples[0].seconds == 2f && partial.pairFrameTimingSamples[0].wallClock.Offset == DateTimeOffset.Now.Offset,
                "primitive fields sampled before deferred output");
            partial.FlushFrameTimingBuffer();
            Require(partial.frameTimingWrittenRows == 19 && partial.pairFrameTimingFlushedCount == 19, "partial failure is not filled to capacity");
            Require(Lines(partial, bytes).Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).Length == 19,
                "partial file contains only observed rows");
            partial.frameTiming.Dispose();
        }
        using (MemoryStream bytes = new MemoryStream())
        {
            RealPlayProbe immediate = Create(false, 3120, bytes);
            UnityEngine.Time.frameCount = 101;
            immediate.RecordFrameTiming(120000, 8);
            Require(immediate.clockSamples == 1 && immediate.frameTimingWrittenRows == 1 && immediate.pairFrameTimingCount == 1,
                "immediate arm samples same numerical buffer");
            UnityEngine.Time.frameCount = 3221;
            immediate.RecordFrameTiming(140000, 9);
            Require(immediate.frameTimingWrittenRows == 2 && immediate.pairFrameTimingCount == 1, "outside window uses normal writer");
            immediate.frameTiming.Dispose();
        }
        Console.WriteLine("PASS frame timing buffer checks=" + checks + "; actual production methods; no Unity native execution");
        return 0;
    }
}
