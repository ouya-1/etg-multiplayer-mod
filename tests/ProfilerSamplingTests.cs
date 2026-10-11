using System;
using System.Collections.Generic;
using System.Globalization;

#pragma warning disable 0414

namespace SamplingTests
{
    public sealed class Process
    {
        public static double CpuMs;
        public static bool FailRead;
        public static Process GetCurrentProcess() { return new Process(); }
        public TimeSpan TotalProcessorTime
        {
            get { if (FailRead) throw new InvalidOperationException("sample unavailable"); return TimeSpan.FromMilliseconds(CpuMs); }
        }
    }
    public static class GC
    {
        public static int Count;
        public static int CollectionCount(int generation) { return Count; }
    }
    public static class Time { public static float unscaledTime = 5f; }
    public sealed class GameManager
    {
        public static GameManager Instance = new GameManager();
        public bool IsLoadingLevel;
    }
    public sealed class Clock { public TimeSpan Elapsed { get { return TimeSpan.FromMilliseconds(100); } } }

    public partial class Probe
    {
        private const int PerfBuckets = 128;
        private const double PerfFrameBucketMs = 1;
        private bool profileEnabled = true, perfReportAlways, perfCpuBaselineValid, perfLastFrameCpuValid;
        private Process perfProcess;
        private TimeSpan perfLastCpu;
        private int perfLastGc0, perfLastFrameGc0;
        private double perfLastFrameCpuMs, perfFramePluginMs, perfCpuMaxMs;
        private long perfCpuSamples, perfGc0Total, perfGcStalls, perfGcWithWorkStalls, perfDescheduledStalls;
        private long perfStallsAttributed, perfStallsOther;
        private readonly long[] perfCpuHistogram = new long[PerfBuckets];
        private readonly long[] perfFrameHistogram = new long[PerfBuckets], perfReceiveHistogram = new long[PerfBuckets];
        private readonly long[] perfDelayHistogram = new long[PerfBuckets], perfFrameWorkHistogram = new long[PerfBuckets];
        private readonly long[] perfPluginHistogram = new long[PerfBuckets];
        private long perfFrameSamples, perfFrameOver50, perfFrameOver100, perfReceiveSamples, perfSlowReceiveFrames;
        private long perfDelaySamples, perfPluginSamples, perfFrameWorkSamples, perfFrameItems, perfFrameItemsPeak;
        private long perfFrameOverBudgetFrames, perfFrameGcOver, perfFrameExplainedOver, perfItemClassOverflow;
        private double perfFrameMaxMs, perfReceiveMaxMs, perfReceiveTotalMs, perfWorstHandlerMs, perfDelayMaxMs;
        private double perfPluginMaxMs, perfFrameWorkMaxMs, perfFrameWorkMs, perfFrameWorstItemMs, perfFrameItemsMs;
        private double perfFrameOverBudgetMaxMs, perfSingleItemMaxMs, perfWindowStart;
        private byte perfWorstHandlerType;
        private readonly List<object> slowHandlerSamples = new List<object>(), perfItemClasses = new List<object>();
        private readonly Clock profileClock = new Clock();
        private double profileWindowStart = -1, profileRealFrameMs = 100, loadingSpanMs, profileLoadMs, profileFrameMaxMs;
        private long perfFrameId, loadingBeginFrame, loadingEndFrame, loadingPhases, profileLoadFrames, profileFrames;
        private bool loadingActive;
        private float perfStallLogAt, perfBurstLogAt;
        private readonly List<object> profileFramePhases = new List<object>();
        private long perfFrameProjectileSpawns, perfSpawnPeakPerFrame, perfFrameEnemySpawns, perfEnemySpawnPeakPerFrame;
        private readonly List<string> logs = new List<string>();
        private void LogBoth(string line) { logs.Add(line); }
        private string TopFramePhases(int count) { return "world=1ms"; }
        private string CombatProfileFrameDetails() { return ""; }
        private void PerfPlugin(double value) { }
        private void PerfFrame(double value) { }
        private void Report(double value) { }
        private void Reset() { }

        // Extracted current production methods are inserted by the runner.
        /* METHODS */

        private static int checks;
        private static void Check(bool condition, string label)
        {
            checks++;
            if (!condition) throw new Exception("FAIL: " + label);
        }
        private static Probe Fresh(bool enabled)
        {
            Process.CpuMs = 0; Process.FailRead = false; GC.Count = 0;
            GameManager.Instance.IsLoadingLevel = false;
            Time.unscaledTime = 5f;
            return new Probe { perfReportAlways = enabled };
        }
        private void Frame(double cpu, int gc, double plugin, double real)
        {
            Process.CpuMs = cpu; GC.Count = gc;
            perfFramePluginMs = plugin; profileRealFrameMs = real;
            Time.unscaledTime += 2;
            ProfileFrame(plugin / 1000);
        }
        private static void Run()
        {
            Probe p = Fresh(false);
            p.Frame(0, 0, 80, 100);
            Check(p.perfDescheduledStalls == 0, "unsampled CPU cannot classify a stall as descheduled");
            Check(p.perfStallsAttributed == 1, "unsampled CPU does not hide measured plugin work");
            Check(!p.perfLastFrameCpuValid && p.perfCpuSamples == 0, "default does not enable expensive sampling");
            Check(p.logs.Exists(x => x.Contains("STALL-OURS") && x.Contains("cpu=unknown")), "stall reports unknown CPU");
            p.Frame(0, 0, 9, 20);
            Check(p.logs.Exists(x => x.Contains("BURST-PLUGIN") && x.Contains("cpu=unknown")), "burst reports unknown CPU");
            p.Frame(0, 0, 1, 100);
            Check(p.perfStallsOther == 1, "unattributed unsampled stall remains other");

            p = Fresh(true);
            p.Frame(100, 5, 80, 100);
            Check(!p.perfLastFrameCpuValid && p.perfCpuSamples == 0, "first read only primes baseline");
            Check(p.perfLastFrameGc0 == 0 && p.perfGc0Total == 0, "baseline GC is not a frame delta");
            p.Frame(180, 7, 80, 100);
            Check(p.perfLastFrameCpuValid && p.perfLastFrameCpuMs == 80, "consecutive CPU sample valid");
            Check(p.perfLastFrameGc0 == 2 && p.perfGc0Total == 2, "same interval GC counted");
            Check(p.perfGcStalls == 1 && p.perfGcWithWorkStalls == 1, "GC classification retains plugin work");
            p.Frame(190, 7, 1, 100);
            Check(p.perfDescheduledStalls == 1, "measured low CPU retains existing classification");
            Process.FailRead = true;
            p.Frame(200, 8, 80, 100);
            Check(!p.perfLastFrameCpuValid && p.perfLastFrameCpuMs == 0 && p.perfLastFrameGc0 == 0, "failed read invalidates stale CPU and GC");
            Check(p.perfDescheduledStalls == 1, "failed read cannot add descheduled stall");
            Process.FailRead = false;
            p.Frame(600, 9, 80, 100);
            Check(!p.perfLastFrameCpuValid, "read recovery primes a new baseline");
            p.Frame(620, 9, 9, 20);
            Check(p.perfLastFrameCpuValid && p.perfLastFrameCpuMs == 20, "recovery resumes consecutive deltas");

            p.perfReportAlways = false;
            p.Frame(1000, 15, 1, 100);
            Check(!p.perfLastFrameCpuValid && !p.perfCpuBaselineValid, "disabled sampling breaks baseline");
            p.perfReportAlways = true;
            p.Frame(1400, 20, 1, 100);
            Check(!p.perfLastFrameCpuValid && p.perfLastFrameGc0 == 0, "reenable excludes unsampled interval");
            p.Frame(1420, 20, 9, 20);
            Check(p.perfLastFrameCpuValid && p.perfLastFrameCpuMs == 20, "reenable recovers normal sample");

            GameManager.Instance.IsLoadingLevel = true;
            long beforeLoad = p.perfCpuSamples;
            p.Frame(2000, 30, 1, 1000);
            Check(!p.perfLastFrameCpuValid && !p.perfCpuBaselineValid, "native load invalidates baseline");
            Check(p.perfCpuSamples == beforeLoad, "native load excluded from CPU distribution");
            GameManager.Instance.IsLoadingLevel = false;
            p.Frame(3000, 40, 1, 100);
            Check(!p.perfLastFrameCpuValid && p.perfLastFrameGc0 == 0, "first postload frame primes without load delta");
            p.Frame(3020, 41, 9, 20);
            Check(p.perfLastFrameCpuMs == 20 && p.perfLastFrameGc0 == 1, "postload second sample covers only gameplay");
            p.PerfReset();
            Check(!p.perfLastFrameCpuValid && !p.perfCpuBaselineValid, "reset invalidates CPU baseline");
            Check(p.perfLastFrameCpuMs == 0 && p.perfLastFrameGc0 == 0 && p.perfCpuSamples == 0, "reset clears frame values and samples");
            p.Frame(4000, 45, 1, 100);
            Check(!p.perfLastFrameCpuValid && p.perfGc0Total == 0, "reset excludes intervening CPU and GC");
            p.Frame(3990, 45, 80, 100);
            Check(!p.perfLastFrameCpuValid, "regressing CPU counter is invalid rather than measured zero");
            p.Frame(4010, 45, 9, 20);
            Check(p.perfLastFrameCpuValid, "counter regression recovers with consecutive sample");
            p.profileEnabled = false;
            p.Frame(4500, 50, 1, 100);
            Check(!p.perfLastFrameCpuValid && !p.perfCpuBaselineValid, "profiling disabled invalidates baseline");
            p.profileEnabled = true;
            p.Frame(5000, 60, 1, 100);
            Check(!p.perfLastFrameCpuValid && p.perfLastFrameGc0 == 0, "profiling restart primes new baseline");
        }
        public static int Main()
        {
            try { Run(); Console.WriteLine("PASS: " + checks + " sampling checks; nativeUnityExecution=false"); return 0; }
            catch (Exception e) { Console.WriteLine(e.Message); return 1; }
        }
    }
}
