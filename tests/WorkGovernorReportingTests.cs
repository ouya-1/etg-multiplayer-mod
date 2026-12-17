using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using EtgMultiplayer;

#pragma warning disable 0169, 0414, 0649

namespace GovernorReportingTests
{
    // Clock, engine and unrelated telemetry stand-ins; reporting and governor
    // methods are extracted unchanged, apart from a report-entry call counter.
    public static class Time
    {
        public static float unscaledTime, realtimeSinceStartup;
    }
    public sealed class GameManager
    {
        public static GameManager Instance = new GameManager();
        public static bool HasInstance { get { return Instance != null; } }
        public bool IsLoadingLevel;
    }
    public sealed class Clock
    {
        public double Seconds;
        public TimeSpan Elapsed { get { return TimeSpan.FromSeconds(Seconds); } }
    }
    public sealed class Probe
    {
        /* REPORT_CONSTANTS */
        /* RECEIVE_LATENCY */
        private sealed class ProfilerState
        {
            public bool profileFramePending, profileFrameLoading;
            public double profilePendingSeconds;
            public long runFramesOver100;
        }
        private readonly ProfilerState profilerState = new ProfilerState();
        private bool verboseLogs;
        private readonly FrameWorkGovernor workGovernor = new FrameWorkGovernor();
        private readonly Clock profileClock = new Clock();
        private bool profileEnabled = true, perfReportAlways = true, loadingActive, perfLastFrameCpuValid;
        private double perfWindowStart = -1, profileWindowStart = -1, profileRealFrameMs;
        private double perfLastFrameCpuMs, perfFramePluginMs, perfCpuMaxMs;
        private int perfLastGc0, perfLastFrameGc0;
        private long perfCpuSamples, perfGc0Total, perfGcStalls, perfGcWithWorkStalls, perfDescheduledStalls;
        private long perfStallsAttributed, perfStallsOther;
        private readonly long[] perfCpuHistogram = new long[PerfBuckets], perfFrameHistogram = new long[PerfBuckets];
        private readonly long[] perfReceiveHistogram = new long[PerfBuckets], perfDelayHistogram = new long[PerfBuckets];
        private readonly long[] perfFrameWorkHistogram = new long[PerfBuckets], perfPluginHistogram = new long[PerfBuckets];
        private long perfFrameSamples, perfFrameOver50, perfFrameOver100, perfReceiveSamples;
        private long perfDelaySamples, perfPluginSamples, perfFrameWorkSamples, perfFrameItems, perfFrameItemsPeak;
        private long perfFrameOverBudgetFrames, perfFrameGcOver, perfFrameExplainedOver, perfItemClassOverflow;
        private double perfFrameMaxMs, perfReceiveMaxMs, perfReceiveTotalMs, perfDelayMaxMs;
        private double perfPluginMaxMs, perfFrameWorkMaxMs, perfFrameWorkMs, perfFrameWorstItemMs, perfFrameItemsMs;
        private double perfFrameOverBudgetMaxMs, perfSingleItemMaxMs;
        private readonly List<object> slowHandlerSamples = new List<object>(), profileFramePhases = new List<object>();
        private double loadingSpanMs, profileLoadMs, profileFrameMaxMs;
        private uint perfFrameId, loadingBeginFrame, loadingEndFrame;
        private long loadingPhases, profileLoadFrames, profileFrames;
        private float perfStallLogAt, perfBurstLogAt;
        private long perfFrameProjectileSpawns, perfSpawnPeakPerFrame, perfFrameEnemySpawns, perfEnemySpawnPeakPerFrame;
        private readonly float[] runFrameRing = new float[4096];
        private int runFrameWrite;
        private long runFrameTotal;
        private float runFrameNextLog;
        private bool frameSeriesEnabled;
        private float[] frameSeries;
        private int frameSeriesWrite;
        private long frameSeriesTotal;
        private float frameSeriesLastDump;
        private string perfAppliedWorstPhase = "test", perfAppliedWindowWorstPhase = "testWindow";
        private double perfAppliedWorstMs = 3.5, perfAppliedWindowMaxMs = 2.5;
        private sealed class PerfItemClass { public long samples, overBudget; public double maxMs; }
        private readonly Dictionary<string, PerfItemClass> perfItemClasses = new Dictionary<string, PerfItemClass>();
        private long PerfItemClassSamplesTotal() { return 3; }
        private long PerfItemClassOverBudgetTotal() { return 1; }
        private string PerfItemWorstClassName() { return "test"; }
        private double PerfItemClassMaxMs(string name) { return 4.5; }
        private readonly List<object> localPlayerMeshes = new List<object>();
        private long playerMeshBytesSent, meshSkippedUnchanged, meshSupersededFrames, meshChunksSent;
        private long meshBudgetDeferrals, meshWindowRejects, meshQueuedFrames, meshQueuedSendBytes;
        private long meshFramesOverWindow, meshFrameBytesMax, meshTickBytesMax, meshTickFramesMax;
        private double meshFrameSendMsMax, meshDirtyLatencyMsMax;
        private const int MeshSendBytesPerTick = 1024, MeshSendFramesPerTick = 4;
        private readonly List<string> logs = new List<string>();
        private int reportCallsOnFrames, statsCalls, dumpCalls, tickLogCalls;
        private bool failLog;
        private void LogBoth(string line)
        {
            if (failLog) throw new InvalidOperationException("injected log failure");
            logs.Add(line);
        }
        private void LogRunFrameStats() { statsCalls++; }
        private void DumpFrameSeries() { dumpCalls++; }
        private void TickLog(float dt) { tickLogCalls++; }
        private void AllocFrameEnd() { }
        private void ProfileMark(string phase) { }
        private void ClearCombatProfileFrame() { }
        private void ReportWorldTickSection(double window) { }
        private void ReportTickSections(double window) { }
        private void ResetPerfCpuSample() { perfLastFrameCpuValid = false; }
        private void PerfCpu(double value) { }
        private void PerfPlugin(double value) { }
        private string PerfCpuLabel() { return "unknown"; }
        private string TopFramePhases(int count) { return ""; }
        private string CombatProfileFrameDetails() { return ""; }
        private void Report(double value) { }
        private void Reset() { }
        /* LEGACY_CACHE */
        /* METHODS */

        private void Frame(double now, bool loading, double milliseconds)
        {
            profileClock.Seconds = now;
            Time.unscaledTime = Time.realtimeSinceStartup = (float)now;
            GameManager.Instance.IsLoadingLevel = loading;
            double profileFrameStart = Time.realtimeSinceStartup - 0.001;
            float dt = (float)(milliseconds / 1000);
            workGovernor.BeginFrame(profileFrameStart * 1000);
            workGovernor.Enter(FrameWorkGovernor.PhaseMesh, profileFrameStart * 1000);
            workGovernor.Exit(profileFrameStart * 1000 + 0.25);
            workGovernor.NoteCreateDeferred(FrameWorkGovernor.CreateClassEnemy);
            int before = workGovernor.TestReportCalls;
            try
            {
                /* UPDATE_TAIL */
            }
            finally { reportCallsOnFrames += workGovernor.TestReportCalls - before; }
        }
        private int ReportCount { get { return logs.FindAll(x => x.StartsWith("PERF ")).Count; } }
        private string LastReport { get { return logs.FindLast(x => x.StartsWith("PERF ")); } }
        private static int checks, failures;
        private static void Check(bool value, string label)
        {
            checks++;
            if (!value) { failures++; Console.WriteLine("FAIL " + label); }
        }
        private static void CurrentSuffix(Probe p, string label)
        {
            string expected = p.workGovernor.ReportLine();
            Check(p.LastReport != null && p.LastReport.EndsWith(" | " + expected), label);
        }
        private static void Cases()
        {
            Probe p = new Probe();
            p.Frame(100, false, 16);
            Check(p.reportCallsOnFrames == 0 && p.ReportCount == 0, "first frame does not format");
            p.Frame(129.999, false, 16);
            Check(p.reportCallsOnFrames == 0 && p.ReportCount == 0, "before deadline does not format");
            p.Frame(130, false, 16);
            Check(p.reportCallsOnFrames == 1 && p.ReportCount == 1, "deadline formats once");
            CurrentSuffix(p, "report includes current closed frame");
            Check(p.LastReport != null && p.LastReport.Contains("PERF frames=3 ")
                && p.LastReport.Contains("FRAMEBUDGET frames=3 ") && p.LastReport.Contains("createEnemy=0/defer=3"),
                "all unsent frames remain counted");
            Check(p.LastReport != null && p.LastReport.Contains("itemClasses=")
                && p.LastReport.Contains(" | mesh local=") && p.LastReport.Contains("bulkWindow=pending=")
                && p.LastReport.Contains("streamStarvedWaits="), "diagnostic sections retained");
            p.Frame(159.999, false, 16);
            Check(p.reportCallsOnFrames == 1, "second interval is quiet");
            p.Frame(160, false, 16);
            Check(p.reportCallsOnFrames == 2 && p.ReportCount == 2, "second interval formats once");
            CurrentSuffix(p, "second report is fresh");

            p = new Probe();
            p.perfReportAlways = false;
            for (int i = 0; i < 600; i++) p.Frame(100 + i, false, 16);
            Check(p.reportCallsOnFrames == 0 && p.ReportCount == 0, "disabled reports do not format");
            Check(p.perfFrameSamples == 600 && p.runFrameTotal == 600 && p.tickLogCalls == 600,
                "disabled reports preserve frame accounting and log tick");
            Check(p.statsCalls > 0, "disabled reports preserve frame stats");
            p.perfReportAlways = true;
            p.Frame(700, false, 16);
            Check(p.reportCallsOnFrames == 1 && p.ReportCount == 1, "reenable retains overdue cadence");
            CurrentSuffix(p, "reenable uses current counters");
            p.perfReportAlways = false;
            p.Frame(730, false, 16);
            p.perfReportAlways = true;
            p.Frame(731, false, 16);
            Check(p.reportCallsOnFrames == 2 && p.ReportCount == 2, "report toggle does not rearm window");

            p = new Probe();
            p.Frame(0, false, 16);
            p.Frame(30, false, 16);
            p.receiveLatencyCore.ObserveHandler(4.0, 19);
            p.receiveLatencyCore.ObserveFrame(4.0);
            p.PerfReset();
            Check(p.receiveLatencyCore.WorstMs == 0.0 && p.receiveLatencyCore.WorstType == 0 &&
                p.receiveLatencyCore.SlowFrames == 0, "reset clears receive latency");
            p.Frame(31, false, 16);
            Check(p.reportCallsOnFrames == 1 && p.ReportCount == 1 && p.perfFrameSamples == 1,
                "reset starts new quiet window");
            p.Frame(60.999, false, 16);
            Check(p.reportCallsOnFrames == 1, "reset boundary remains quiet");
            p.Frame(61, false, 16);
            Check(p.reportCallsOnFrames == 2 && p.ReportCount == 2, "reset deadline formats once");
            CurrentSuffix(p, "reset preserves cumulative governor");

            p = new Probe();
            p.Frame(100, false, 16);
            p.Frame(130, true, 1200);
            p.Frame(160, true, 1300);
            Check(p.reportCallsOnFrames == 0 && p.ReportCount == 0, "loading does not format");
            Check(p.perfFrameSamples == 1 && p.profileLoadFrames == 2 && p.runFrameTotal == 1,
                "loading distribution stays excluded");
            p.Frame(161, false, 16);
            Check(p.reportCallsOnFrames == 1 && p.ReportCount == 1, "postload overdue report once");
            CurrentSuffix(p, "postload governor has latest closed frame");
            p = new Probe();
            p.Frame(100, true, 1000);
            p.Frame(200, true, 1000);
            p.Frame(201, false, 16);
            Check(p.ReportCount == 0 && p.reportCallsOnFrames == 0, "initial loading does not prime report");
            p.Frame(231, false, 16);
            Check(p.ReportCount == 1 && p.reportCallsOnFrames == 1, "initial loading first gameplay window");

            p = new Probe();
            p.profileEnabled = false;
            p.Frame(100, false, 16);
            p.Frame(160, false, 16);
            Check(p.reportCallsOnFrames == 0 && p.perfFrameSamples == 0, "disabled profiling does not format");
            p.profileEnabled = true;
            p.Frame(200, false, 16);
            Check(p.reportCallsOnFrames == 0, "profiling enable primes first window");
            p.Frame(230, false, 16);
            Check(p.reportCallsOnFrames == 1, "profiling enabled deadline reports");
            p.profileEnabled = false;
            p.Frame(260, false, 16);
            p.profileEnabled = true;
            p.Frame(261, false, 16);
            Check(p.reportCallsOnFrames == 2, "profiling reenable retains prior cadence");
            CurrentSuffix(p, "profiling reenable current counters");

            p = new Probe();
            p.frameSeriesEnabled = true;
            p.Frame(100, false, 16);
            p.Frame(115, false, 16);
            p.Frame(130, false, 16);
            Check(p.frameSeriesTotal == 3 && p.dumpCalls == 2 && p.statsCalls == 2,
                "frame series and stats cadence retained");
            p = new Probe();
            p.Frame(100, false, 60);
            p.Frame(130, false, 120);
            // The production frame delta enters ProfileBeginFrame as float seconds.
            Check(p.perfFrameOver50 == 2 && p.perfFrameOver100 == 1 && p.perfFrameMaxMs == (double)0.120f * 1000.0,
                "long frames remain visible");
            p = new Probe();
            p.Frame(100, false, 16);
            p.Frame(1000, false, 16);
            Check(p.ReportCount == 1 && p.reportCallsOnFrames == 1, "large gap reports once not catchup");
            p.Frame(1000, false, 16);
            Check(p.ReportCount == 1 && p.reportCallsOnFrames == 1, "same timestamp does not duplicate");

            p = new Probe();
            p.Frame(100, false, 16);
            p.runFrameNextLog = 1000;
            p.failLog = true;
            bool caught = false;
            try { p.Frame(130, false, 16); }
            catch (InvalidOperationException e) { caught = e.Message == "injected log failure"; }
            Check(caught && p.reportCallsOnFrames == 1, "log failure is not swallowed");
            p.failLog = false;
            p.Frame(131, false, 16);
            Check(p.ReportCount == 0 && p.reportCallsOnFrames == 1, "log failure preserves advanced deadline");
            p.Frame(160, false, 16);
            Check(p.ReportCount == 1 && p.reportCallsOnFrames == 2, "log failure next interval recovers");

            p = new Probe();
            for (int i = 0; i <= 3600; i++) p.Frame(100 + i / 60.0, false, 1000.0 / 60.0);
            Check(p.reportCallsOnFrames == 2 && p.ReportCount == 2, "3601 frames format only two reports");
            Check(p.perfFrameSamples == 3601 && p.runFrameTotal == 3601
                && p.LastReport.Contains("FRAMEBUDGET frames=3601 "), "3601 frames retain all samples");
            CurrentSuffix(p, "long sequence reports current governor");
            p.workGovernor.NoteCreateDeferred(FrameWorkGovernor.CreateClassEnemy);
            int directBefore = p.workGovernor.TestReportCalls;
            string direct = p.PerfLine("DIRECT");
            Check(p.workGovernor.TestReportCalls - directBefore == 1
                && direct.StartsWith("DIRECT ") && direct.EndsWith(" | " + p.workGovernor.ReportLine()),
                "direct report formats fresh state once");

            foreach (string culture in new[] { "en-US", "fr-FR" })
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                p = new Probe();
                p.Frame(100, false, 16);
                p.Frame(130, false, 16);
                CurrentSuffix(p, "existing format preserved " + culture);
            }
            System.Threading.Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
        }
        public static int Main()
        {
            try { Cases(); }
            catch (Exception e) { failures++; Console.WriteLine("UNEXPECTED " + e); }
            Console.WriteLine("GOVERNOR-REPORT checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
