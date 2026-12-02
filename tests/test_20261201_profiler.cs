using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

#pragma warning disable 0414, 0649

namespace UnityEngine
{
    public static class Time
    {
        public static float unscaledTime, unscaledDeltaTime;
        public static int frameCount;
        public static EtgMultiplayer.Clock Clock;
        public static float realtimeSinceStartup { get { return (float)Clock.Seconds; } }
    }
}

namespace EtgMultiplayer
{
    using UnityEngine;

    public sealed class Process
    {
        public static double CpuMs;
        public static bool FailRead;
        public static Process GetCurrentProcess() { return new Process(); }
        public TimeSpan TotalProcessorTime
        {
            get
            {
                if (FailRead) throw new InvalidOperationException("sample unavailable");
                return TimeSpan.FromMilliseconds(CpuMs);
            }
        }
    }

    public static class GC
    {
        public static int Count;
        public static int CollectionCount(int generation) { return Count; }
    }

    public static class Stopwatch { public const long Frequency = 1000000; }

    public sealed class Clock
    {
        public double Seconds;
        public int TickReads;
        public TimeSpan Elapsed { get { return TimeSpan.FromSeconds(Seconds); } }
        public long ElapsedTicks { get { TickReads++; return (long)Math.Round(Seconds * Stopwatch.Frequency); } }
    }

    public sealed class GameManager
    {
        private static readonly GameManager current = new GameManager();
        public static bool Available = true;
        public static bool ReturnNull, ThrowOnRead;
        public static int InstanceReads;
        public static GameManager Instance
        {
            get
            {
                InstanceReads++;
                if (!Available || ThrowOnRead) throw new InvalidOperationException("native GameManager absent");
                return ReturnNull ? null : current;
            }
        }
        public static bool HasInstance { get { return Available; } }
        public bool IsLoadingLevel;
    }

    public static class PerfArms { public static void Tick(float now) { } }

    public sealed class GovernorStub
    {
        public int Begins;
        public void BeginFrame(double now) { Begins++; }
        public void EndFrame(double now, double realMs) { }
    }

    public sealed class UdpStub { public void TickNetworkEmulation() { } }

    public static class DrawSmoothing { public static void Tick() { } }

    public sealed class SocketStub
    {
        public Clock Clock;
        public double FlushMs;
        public void FlushFrame() { Clock.Seconds += FlushMs / 1000.0; }
    }

    public partial class EtgMultiplayerPlugin
    {
        /* CONSTANTS */
        /* GHOST_FIELDS */
        private readonly Clock profileClock = new Clock();
        private readonly GovernorStub workGovernor = new GovernorStub();
        private UdpStub udpTransport;
        private double preludeMs, logTailMs, allocTailMs, resetTailMs;
        private int preludeCollections, allocBegins, allocEnds;
        private void TickCrestConversation()
        {
            profileClock.Seconds += preludeMs / 1000.0;
            Process.CpuMs += preludeMs;
            GC.Count += preludeCollections;
        }
        private void TickHudCorner() { }
        private void TickNpcResponses(bool late) { }
        private void TickNpcConversationLocks(bool late) { }
        private void TickNpcTransactions() { }
        private void TickGunonReplays() { }
        private void TickGuideReplays() { }
        private void TickConvictReplays() { }
        private void AllocFrameBegin() { allocBegins++; }
        private void ResetEnvironmentScanBudget() { }
        private void ResetHostHitBudget() { }
        private void AllocMarkTail() { }
        private void TickLog(float dt) { profileClock.Seconds += logTailMs / 1000.0; Process.CpuMs += logTailMs; }
        private void TickFileLog(float dt) { }
        private void SyncUiLanguageState() { }
        private void AllocFrameEnd() { allocEnds++; profileClock.Seconds += allocTailMs / 1000.0; Process.CpuMs += allocTailMs; }
        private void TickNativeSessionExit() { profileClock.Seconds += resetTailMs / 1000.0; Process.CpuMs += resetTailMs; }
        private void TickNativeSessionExitTeardown() { }
        private void TickPeerMaintenance(float dt) { }
        private void TickSend(float dt) { }
        private double beginSeconds = 5.0;
        private bool profileEnabled = true, perfReportAlways, perfCpuBaselineValid, perfLastFrameCpuValid, verboseLogs = true;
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
        private double profileWindowStart = -1, profileRealFrameMs, loadingSpanMs, profileLoadMs, profileFrameMaxMs;
        private double profileMarkTicks, profilePendingSeconds;
        private uint perfFrameId, loadingBeginFrame, loadingEndFrame;
        private long loadingPhases, profileLoadFrames, profileFrames;
        private bool loadingActive, profileFramePending, profileFrameLoading;
        private float perfStallLogAt, perfBurstLogAt;
        private readonly Dictionary<string, double> profileFramePhases = new Dictionary<string, double>();
        private readonly Dictionary<string, double> profileTotals = new Dictionary<string, double>();
        private long perfFrameProjectileSpawns, perfSpawnPeakPerFrame, perfFrameEnemySpawns, perfEnemySpawnPeakPerFrame;
        private readonly float[] runFrameRing = new float[4096];
        private int runFrameWrite;
        private long runFrameTotal, runFramesOver100;
        private float runFrameNextLog;
        private bool frameSeriesEnabled;
        private float[] frameSeries;
        private int frameSeriesWrite;
        private long frameSeriesTotal;
        private float frameSeriesLastDump;
        private readonly List<string> logs = new List<string>();
        private int tickReports, worldReports;
        private readonly Dictionary<byte, long> profileRecvCount = new Dictionary<byte, long>();
        private readonly Dictionary<byte, long> profileRecvBytes = new Dictionary<byte, long>();
        private readonly Dictionary<byte, long> profileRecvInvalid = new Dictionary<byte, long>();
        private readonly Dictionary<byte, long> profileHandlerTicks = new Dictionary<byte, long>();
        private readonly Dictionary<byte, long> profileHandlerMaxTicks = new Dictionary<byte, long>();
        private readonly long[] profileQueueHistogram = new long[QueueBuckets];
        private long profileRecvTotal, profileRecvInvalidTotal, profileEntityRecords;
        private long profileQueueDepthMax, profileQueueDepthTotal, profileQueueSamples;
        private long profileRetries, profileDeferred, profileMerged, profileStaleSamples;
        private long profileSends, profileSendBytes, profileSpawns, profileLookups, profileLogs;
        private long pumpOverflow, pumpOverflowBytes, pumpHardStop, pumpLeftoverPeak;
        private long receiveBufferBytes, receivePhys, receiveStaged, receiveStagedFrames, perfCombatHitSamples;
        private double perfCombatHitApplyMs, perfCombatHitApplyMaxMs, perfCombatHitIndexMs, perfCombatHitIndexMaxMs;
        private double playerGhostMs, companionGhostMs, enemyGhostMs;
        private void TickGhosts(float dt) { profileClock.Seconds += playerGhostMs / 1000.0; }
        private void TickCompanions(float dt) { profileClock.Seconds += companionGhostMs / 1000.0; }
        private void TickEnemySync(float dt) { profileClock.Seconds += enemyGhostMs / 1000.0; }
        private double latePrefixMs, latePastSceneMs, lateFlushMs;
        private bool lateStartsLoad;
        private SocketStub steamSocketsTransport;
        private void TickBlackHoleAuthority() { profileClock.Seconds += latePrefixMs / 1000.0; }
        private void TickNpcGunslingTasks(bool late) { }
        private void TickNpcWinchesterGames() { }
        private void TickDoctorPresentation() { }
        private void PrepareRemoteBabyDragun() { }
        private void TickPastScene()
        {
            profileClock.Seconds += latePastSceneMs / 1000.0;
            if (lateStartsLoad) GameManager.Instance.IsLoadingLevel = true;
        }
        private void TickClientPilotPastPlay() { }
        private void AllocLateProbe() { }
        private void FlushBirthGroupBatch(bool force) { }
        private void FlushStateCoalescer() { profileClock.Seconds += lateFlushMs / 1000.0; }
        private void LogBoth(string line) { logs.Add(line); }
        private void LogRunFrameStats() { }
        private void DumpFrameSeries() { }
        private string PerfLine(string tag) { return tag; }
        private void ReportWorldTickSection(double seconds) { worldReports++; }
        private void ReportTickSections(double seconds) { tickReports++; }
        private void ResetTickSectionWindow() { }

        /* METHODS */

        private static int checks;
        private static void Check(bool condition, string label)
        {
            checks++;
            if (!condition) throw new Exception("FAIL: " + label);
        }

        private static bool Near(double actual, double expected) { return Math.Abs(actual - expected) < 0.01; }

        private static EtgMultiplayerPlugin Fresh(bool sampleCpu)
        {
            Process.CpuMs = 0; Process.FailRead = false; GC.Count = 0;
            GameManager.Available = true;
            GameManager.ReturnNull = GameManager.ThrowOnRead = false;
            GameManager.Instance.IsLoadingLevel = false;
            GameManager.InstanceReads = 0;
            Time.unscaledTime = 5f;
            EtgMultiplayerPlugin probe = new EtgMultiplayerPlugin { perfReportAlways = sampleCpu };
            Time.Clock = probe.profileClock;
            return probe;
        }

        private void Begin(double elapsedMs, double cpu, int collections)
        {
            beginSeconds += elapsedMs / 1000.0;
            profileClock.Seconds = beginSeconds;
            Time.unscaledTime = (float)beginSeconds;
            Time.frameCount++;
            Process.CpuMs = cpu; GC.Count = collections;
            ProfileBeginFrame((float)(elapsedMs / 1000.0));
            ProfileBegin();
        }

        private void Work(double milliseconds, string phase)
        {
            ProfileCombatBegin();
            profileClock.Seconds += milliseconds / 1000.0;
            ProfileCombatMark(CombatProfilePart.Telegraphs);
            ProfileMark(phase);
        }

        private void End(bool loading)
        {
            GameManager.Instance.IsLoadingLevel = loading;
            ProfileFrame(profileClock.Seconds - beginSeconds);
        }

        private void UpdateEntry(double elapsedMs, double cpu, int collections)
        {
            beginSeconds += elapsedMs / 1000.0;
            profileClock.Seconds = beginSeconds;
            Time.unscaledTime = (float)beginSeconds;
            Time.unscaledDeltaTime = (float)(elapsedMs / 1000.0);
            Time.frameCount++;
            Process.CpuMs = cpu; GC.Count = collections;
            ProductionUpdatePrelude();
        }

        private static void Run()
        {
            EtgMultiplayerPlugin probe = Fresh(false);
            probe.frameSeriesEnabled = true;
            probe.Begin(7.2, 0, 0);
            probe.Work(183, "ghosts");
            probe.perfFrameWorkMs = 12;
            probe.perfFrameItemsMs = 10;
            probe.perfFrameWorstItemMs = 10;
            probe.perfFrameItems = 1;
            probe.perfFrameProjectileSpawns = 16;
            probe.End(false);
            Check(probe.perfFrameSamples == 0 && probe.logs.Count == 0, "frame end waits for the real game duration");
            probe.Begin(190, 0, 0);
            Check(probe.perfStallsAttributed == 1 && probe.perfStallsOther == 0, "183ms spike belongs to the 190ms game frame");
            Check(probe.logs.Exists(line => line.Contains("STALL-OURS frame=190ms plugin=183.0ms cpu=unknown")
                && line.Contains("ghosts=183.0ms") && line.Contains("telegraphs=183.000ms")), "spike retains its phases and combat parts");
            Check(!probe.logs.Exists(line => line.StartsWith("BURST-PLUGIN")), "no frame7plugin183 burst");
            Check(probe.perfFrameSamples == 1 && probe.perfPluginSamples == 1
                && Near(probe.perfFrameMaxMs, 190) && Near(probe.perfPluginMaxMs, 183), "histograms preserve full game time and plugin time");
            Check(probe.perfCpuSamples == 0 && !probe.perfLastFrameCpuValid,
                "default profiling does not enable expensive CPU sampling");
            Check(probe.frameSeriesTotal == 1 && Near(probe.frameSeries[0], 190), "frame CSV receives the actual game interval");
            Check(probe.perfFrameExplainedOver == 1 && probe.perfFrameWorkMaxMs == 12
                && probe.perfSpawnPeakPerFrame == 16, "work budget and spawn peaks belong to the completed frame");
            Check(probe.profileFramePhases.Count == 0 && probe.combatProfileFrame[(int)CombatProfilePart.Telegraphs] == 0,
                "next frame starts with empty phase accumulators");
            probe.Work(1, "world"); probe.End(false); probe.Begin(7.2, 0, 0);
            Check(probe.perfStallsOther == 0 && probe.perfStallsAttributed == 1 && probe.perfFrameSamples == 2,
                "spike does not leak into next frame otherStalls");
            probe.Work(9, "net"); probe.End(false); probe.Begin(16, 0, 0);
            Check(probe.logs.Exists(line => line.Contains("BURST-PLUGIN frame=16.0ms plugin=9.0ms")
                && line.Contains("net=9.0ms")), "normal plugin bursts retain their diagnostic format");
            probe.Work(1, "world"); probe.End(false); probe.Begin(650, 0, 0);
            Check(probe.perfStallsOther == 1 && Near(probe.perfFrameMaxMs, 650), "long native game frame is not replaced by plugin duration");

            probe = Fresh(true); probe.Begin(7.2, 10, 3);
            probe.Work(183, "ghosts"); probe.End(false); probe.Begin(190, 195, 4);
            Check(probe.perfGcStalls == 1 && probe.perfGcWithWorkStalls == 1 && probe.perfStallsOther == 0,
                "GC spike and plugin work share the completed game frame");
            Check(probe.perfLastFrameGc0 == 1 && Near(probe.perfLastFrameCpuMs, 185)
                && probe.perfCpuSamples == 1, "CPU and GC span begin-to-begin including work after plugin Update");
            probe.Work(1, "world"); probe.End(false); probe.Begin(7.2, 197, 4);
            Check(probe.perfLastFrameGc0 == 0 && probe.perfGcStalls == 1, "GC does not leak into the following frame");
            probe.Work(80, "world"); probe.End(false); probe.Begin(100, 198, 4);
            Check(probe.perfDescheduledStalls == 1, "measured low CPU keeps descheduling diagnosis");
            Process.FailRead = true;
            probe.Work(80, "world"); probe.End(false); probe.Begin(100, 280, 4);
            Check(!probe.perfLastFrameCpuValid && probe.perfStallsAttributed == 1,
                "failed CPU read reports unknown without hiding plugin work");
            Process.FailRead = false;
            probe.Work(1, "world"); probe.End(false); probe.Begin(16, 400, 5);
            Check(!probe.perfLastFrameCpuValid && probe.perfLastFrameGc0 == 0, "failed CPU read recovery primes baseline");
            probe.perfReportAlways = false;
            probe.Work(1, "world"); probe.End(false); probe.Begin(16, 500, 6);
            Check(!probe.perfLastFrameCpuValid && !probe.perfCpuBaselineValid,
                "sampling toggle discards the previous CPU baseline");
            probe.perfReportAlways = true;
            probe.Work(1, "world"); probe.End(false); probe.Begin(16, 600, 7);
            Check(!probe.perfLastFrameCpuValid && probe.perfLastFrameGc0 == 0,
                "sampling reenable excludes the unsampled interval");
            probe.Work(1, "world"); probe.End(false); probe.Begin(16, 590, 7);
            Check(!probe.perfLastFrameCpuValid, "regressing CPU counter is unknown");
            probe.Work(1, "world"); probe.End(false); probe.Begin(16, 602, 7);
            Check(probe.perfLastFrameCpuValid && Near(probe.perfLastFrameCpuMs, 12),
                "CPU counter regression recovers with consecutive deltas");

            probe = Fresh(true); probe.Begin(7.2, 0, 0);
            probe.Work(183, "ghosts"); probe.End(false);
            GameManager.Instance.IsLoadingLevel = true;
            probe.Begin(190, 185, 0);
            Check(probe.perfStallsAttributed == 1 && probe.profileLoadFrames == 0, "entering load does not erase preceding gameplay spike");
            probe.Work(2, "world"); probe.perfFrameWorkMs = 15; probe.perfFrameProjectileSpawns = 100;
            probe.End(true);
            GameManager.Instance.IsLoadingLevel = false;
            probe.Begin(900, 300, 2);
            Check(probe.profileLoadFrames == 1 && Near(probe.profileLoadMs, 900)
                && probe.perfFrameSamples == 1, "load flag follows its frame when next frame is gameplay");
            Check(probe.perfCpuBaselineValid && !probe.perfLastFrameCpuValid && probe.perfLastFrameGc0 == 0
                && probe.perfCpuSamples == 1 && probe.perfGc0Total == 0
                && probe.perfFrameWorkMs == 0 && probe.perfFrameProjectileSpawns == 0,
                "load rearms CPU baseline without recording loading work or collections");
            probe.Work(1, "world"); probe.End(false); probe.Begin(16, 320, 3);
            Check(probe.perfLastFrameCpuValid && Near(probe.perfLastFrameCpuMs, 20) && probe.perfLastFrameGc0 == 1
                && probe.perfCpuSamples == 2 && probe.perfGc0Total == 1
                && probe.loadingEndFrame == 3, "first postload CPU and GC cover only its own combat frame");
            Check(probe.perfFrameWorkMaxMs == 0 && probe.perfSpawnPeakPerFrame == 0,
                "load work and spawns stay outside gameplay distributions");
            probe.Work(9, "world"); probe.End(false); probe.Begin(16, 332, 3);
            Check(probe.perfLastFrameCpuValid && Near(probe.perfLastFrameCpuMs, 12), "postload CPU sampling resumes");

            probe.Work(183, "ghosts"); probe.End(false); probe.PerfReset(); probe.Begin(190, 517, 4);
            Check(probe.perfFrameSamples == 0 && !probe.perfLastFrameCpuValid, "session reset drops pending attribution and primes fresh CPU");
            probe.Work(183, "ghosts"); probe.End(false); probe.profileEnabled = false; probe.Begin(190, 702, 5);
            Check(!probe.profileFramePending && !probe.perfCpuBaselineValid, "disabled profiling drops pending frame and CPU baseline");
            probe.profileEnabled = true; probe.Begin(7.2, 704, 5);
            Check(probe.perfFrameSamples == 0 && !probe.perfLastFrameCpuValid, "reenable cannot inherit disabled interval");
            probe.Work(1, "world"); probe.End(false); probe.Begin(16, 716, 5);
            Check(probe.perfFrameSamples == 1 && Near(probe.perfLastFrameCpuMs, 12), "reenable records new frames normally");

            probe = Fresh(false); probe.Begin(7.2, 0, 0);
            probe.Work(1, "ghosts"); probe.End(false); probe.Begin(16, 0, 0);
            probe.Work(183, "ghosts"); probe.End(false); probe.Begin(10010, 0, 0);
            Check(probe.tickReports == 1 && probe.worldReports == 1
                && probe.logs.FindAll(line => line.StartsWith("PROFILE window=")).Count == 1,
                "window still publishes PROFILE TICKS and world diagnostics");
            Check(probe.logs.Exists(line => line.StartsWith("PROFILE window=")
                && line.Contains("frames=2 ") && line.Contains("plugin=184ms")) && probe.profileTotals.Count == 0,
                "window reports the completed phases before resetting");

            probe = Fresh(false); probe.Begin(7.2, 0, 0);
            probe.Work(3, "ghosts"); probe.End(false);
            probe.profileClock.Seconds += 0.120;
            probe.latePrefixMs = 1;
            probe.latePastSceneMs = 180;
            probe.lateFlushMs = 2;
            probe.steamSocketsTransport = new SocketStub { Clock = probe.profileClock, FlushMs = 4 };
            probe.LateUpdate();
            Check(Near(probe.profileFramePhases["late"] * 1000, 187)
                && Near(probe.profileTotals["late"] * 1000, 187),
                "LateUpdate measures its own work and excludes intervening game time");
            Check(Near(probe.perfFramePluginMs, 190) && Near(probe.profilePendingSeconds * 1000, 190)
                && probe.perfFrameSamples == 0, "LateUpdate spike is attributed to the same pending frame");
            Check(Near(probe.profileFramePhases["ghosts"] * 1000, 3)
                && Near(probe.combatProfileFrame[(int)CombatProfilePart.Telegraphs], 3),
                "LateUpdate does not alter Update or combat subphases");
            probe.Begin(320, 0, 0);
            Check(probe.perfStallsAttributed == 1 && probe.perfStallsOther == 0
                && probe.logs.Exists(line => line.Contains("STALL-OURS frame=320ms plugin=190.0ms")
                    && line.Contains("late=187.0ms") && line.Contains("ghosts=3.0ms")),
                "LateUpdate spike settles against the full game frame");
            probe.Work(1, "world"); probe.End(false);
            probe.latePrefixMs = probe.latePastSceneMs = probe.lateFlushMs = 0;
            probe.steamSocketsTransport = null;
            probe.LateUpdate(); probe.Begin(7.2, 0, 0);
            Check(probe.perfStallsAttributed == 1 && probe.perfStallsOther == 0
                && probe.perfFrameSamples == 2 && probe.profileFramePhases.Count == 0,
                "LateUpdate spike and phase cannot leak into next frame");

            probe = Fresh(true); probe.Begin(7.2, 0, 0);
            probe.Work(3, "world"); probe.End(false); probe.latePastSceneMs = 180;
            probe.LateUpdate(); probe.Begin(190, 185, 1);
            Check(probe.perfGcStalls == 1 && probe.perfGcWithWorkStalls == 1
                && probe.perfLastFrameGc0 == 1, "LateUpdate GC belongs to the same plugin work interval");

            probe = Fresh(true); probe.Begin(7.2, 0, 0);
            probe.Work(3, "world"); probe.End(false);
            probe.lateStartsLoad = true; probe.latePastSceneMs = 180; probe.LateUpdate();
            GameManager.Instance.IsLoadingLevel = false;
            probe.Begin(900, 200, 2);
            Check(probe.profileLoadFrames == 1 && Near(probe.profileLoadMs, 900)
                && probe.perfFrameSamples == 0 && probe.perfCpuBaselineValid && !probe.perfLastFrameCpuValid
                && probe.perfCpuSamples == 0 && probe.perfGc0Total == 0,
                "load started during LateUpdate stays out of gameplay distributions");

            foreach (bool collected in new bool[] { false, true })
            {
                probe = Fresh(true); probe.Begin(7.2, 0, 0);
                probe.Work(1, "world"); probe.End(true); probe.Begin(900, 1000, 20);
                probe.Work(1, "world"); probe.End(true); probe.Begin(900, 3000, 50);
                Check(probe.perfCpuSamples == 0 && probe.perfGc0Total == 0 && probe.perfCpuBaselineValid,
                    "each loading frame refreshes baseline without sampling load cost");
                probe.Work(183, "ghosts"); probe.End(false); probe.Begin(190, 3185, collected ? 51 : 50);
                Check(probe.perfLastFrameCpuValid && Near(probe.perfLastFrameCpuMs, 185)
                    && probe.PerfCpuLabel() == "185.0ms" && probe.perfCpuSamples == 1
                    && probe.perfLastFrameGc0 == (collected ? 1 : 0) && probe.perfGc0Total == (collected ? 1 : 0),
                    "first combat stall after loading has known CPU and its own GC delta");
                Check(probe.perfStallsOther == 0 && probe.perfDescheduledStalls == 0
                    && probe.perfGcStalls == (collected ? 1 : 0) && probe.perfGcWithWorkStalls == (collected ? 1 : 0)
                    && probe.perfStallsAttributed == (collected ? 0 : 1),
                    "first postload stall keeps GC-first or plugin classification");
            }

            foreach (bool alreadyLoading in new bool[] { false, true })
                for (int missingMode = 0; missingMode < 3; missingMode++)
                {
                    probe = Fresh(false); probe.Begin(7.2, 0, 0);
                    probe.Work(3, "world"); probe.End(alreadyLoading);
                    int readsBefore = GameManager.InstanceReads;
                    GameManager.Available = missingMode != 0;
                    GameManager.ReturnNull = missingMode == 1;
                    GameManager.ThrowOnRead = missingMode == 2;
                    probe.latePastSceneMs = 2;
                    bool lateThrew = false;
                    try { probe.LateUpdate(); }
                    catch (Exception) { lateThrew = true; }
                    Check(!lateThrew, "missing LateUpdate singleton cannot throw into the game loop");
                    Check(probe.profileFramePending && probe.profileFrameLoading == alreadyLoading
                        && Near(probe.perfFramePluginMs, 5) && Near(probe.profilePendingSeconds * 1000, 5)
                        && Near(probe.profileFramePhases["late"] * 1000, 2),
                        "missing LateUpdate singleton preserves load marker and measured work");
                    Check(GameManager.InstanceReads - readsBefore == (missingMode == 0 ? 0 : 1),
                        "LateUpdate singleton lookup honors HasInstance without retrying");
                }

            probe = Fresh(false); probe.latePastSceneMs = 180; probe.LateUpdate();
            Check(probe.perfFramePluginMs == 0 && probe.profileFramePhases.Count == 0,
                "LateUpdate before a profiled Update cannot create a pending frame");
            probe.Begin(7.2, 0, 0); probe.Work(3, "world"); probe.End(false);
            probe.profileEnabled = false; probe.LateUpdate();
            Check(probe.perfFramePluginMs == 3 && !probe.profileFramePhases.ContainsKey("late"),
                "disabled profiler ignores LateUpdate work");

            probe = Fresh(false); probe.Begin(7.2, 0, 0);
            int firstGhostFrame = Time.frameCount;
            probe.playerGhostMs = 2; probe.companionGhostMs = 7; probe.enemyGhostMs = 3;
            probe.GhostTicks(0.016f); probe.profileClock.Seconds += 0.005;
            Check(probe.perfFramePluginMs == 0, "ghost subphases do not double-count plugin time");
            Check(probe.profileTotals.Count == 0, "ghost subphases stay outside parent phase totals");
            probe.ProfileMark("ghosts"); probe.End(false); probe.Begin(25, 0, 0);
            Check(Near(probe.perfPluginMaxMs, 17), "parent ghosts includes measured children and residual once");
            int secondGhostFrame = Time.frameCount;
            probe.playerGhostMs = 4; probe.companionGhostMs = 1; probe.enemyGhostMs = 5;
            probe.GhostTicks(0.016f); probe.profileClock.Seconds += 0.003;
            probe.ProfileMark("ghosts"); probe.End(false);
            Check(probe.ghostProfileCount[0] == 2 && probe.ghostProfileCount[1] == 2 && probe.ghostProfileCount[2] == 2
                && Near(probe.ghostProfileTotalMs[0], 6) && Near(probe.ghostProfileTotalMs[1], 8)
                && Near(probe.ghostProfileTotalMs[2], 8), "ghost subphases independently accumulate count and elapsed work");
            probe.Begin(10010, 0, 0);
            string ghostLine = probe.logs.FindLast(line => line.StartsWith("PROFILE   ghostParts:"));
            Check(ghostLine != null
                && ghostLine.Contains("players[n=2 total=6.000ms max=4.000ms peakFrame=" + secondGhostFrame + "]")
                && ghostLine.Contains("companions[n=2 total=8.000ms max=7.000ms peakFrame=" + firstGhostFrame + "]")
                && ghostLine.Contains("enemies[n=2 total=8.000ms max=5.000ms peakFrame=" + secondGhostFrame + "]"),
                "ghost report includes independent count total max and peak frame");
            Check(probe.logs.Exists(line => line.StartsWith("PROFILE window=") && line.Contains("plugin=30ms")),
                "window plugin total does not add ghost subphases a second time");
            for (int part = 0; part < 3; part++)
                Check(probe.ghostProfileCount[part] == 0 && probe.ghostProfileTotalMs[part] == 0
                    && probe.ghostProfileMaxMs[part] == 0 && probe.ghostProfilePeakFrame[part] == 0,
                    "ghost window reset clears count total max and peak identity");
            probe.profileEnabled = false;
            int beforeReads = probe.profileClock.TickReads;
            int beforeLogs = probe.logs.Count;
            probe.GhostTicks(0.016f); probe.ReportGhostProfile();
            Check(probe.profileClock.TickReads == beforeReads && probe.logs.Count == beforeLogs
                && probe.ghostProfileCount[0] == 0 && probe.ghostProfileCount[1] == 0 && probe.ghostProfileCount[2] == 0,
                "disabled ghosts profiling reads no clock and records no samples");
            probe.profileEnabled = true; probe.playerGhostMs = probe.companionGhostMs = probe.enemyGhostMs = 1;
            probe.GhostTicks(0.016f); probe.ReportGhostProfile();
            Check(probe.logs.FindLast(line => line.StartsWith("PROFILE   ghostParts:"))
                .Contains("companions[n=1 total=1.000ms max=1.000ms"), "new ghost window excludes previous peaks");

            probe = Fresh(false); probe.verboseLogs = false; probe.Begin(7.2, 0, 0);
            int combatFrame = Time.frameCount;
            probe.ProfileCombatBegin(); probe.profileClock.Seconds += 0.004;
            probe.ProfileCombatMark(CombatProfilePart.Core);
            probe.ProfileMark("combat"); probe.End(false); probe.Begin(25, 0, 0);
            probe.End(false); probe.Begin(10010, 0, 0);
            Check(probe.logs.FindAll(line => line.StartsWith("PROFILE   combat-part")).Count == 1
                && probe.logs.Contains("PROFILE   combat-parts(name,n,totalMs,maxMs,peakFrame): core,1,4.000,4.000," + combatFrame),
                "quiet profiler window emits the packed combat report");
            Check(probe.combatProfileCount[(int)CombatProfilePart.Core] == 0, "quiet report resets the combat window");
            probe = Fresh(true); probe.UpdateEntry(7.2, 0, 0);
            probe.Work(1, "world"); probe.ProductionUpdateTail(0.0072f, probe.beginSeconds);
            probe.preludeMs = 180; probe.UpdateEntry(7.2, 3, 0);
            Check(Near(probe.perfLastFrameCpuMs, 3) && probe.perfLastFrameGc0 == 0
                && probe.perfCpuSamples == 1 && Near(probe.perfPluginMaxMs, 1),
                "current prelude cannot pollute previous CPU or GC sample");
            Check(Near(probe.perfFramePluginMs, 180) && Near(probe.profileFramePhases["prelude"] * 1000, 180),
                "prelude records current frame business before the former mid-Update entry");
            probe.ProductionUpdateTail(0.0072f, probe.beginSeconds);
            probe.preludeMs = 0; probe.UpdateEntry(190, 188, 0);
            Check(Near(probe.perfLastFrameCpuMs, 185) && probe.perfStallsAttributed == 1 && probe.perfStallsOther == 0
                && probe.logs.Exists(line => line.Contains("STALL-OURS frame=190ms plugin=180.0ms cpu=185.0ms")
                    && line.Contains("prelude=180.0ms")), "180ms prelude settles with its own full game frame and CPU");
            probe.ProductionUpdateTail(0.190f, probe.beginSeconds);
            probe.preludeMs = 180; probe.preludeCollections = 1; probe.UpdateEntry(16, 190, 0);
            Check(Near(probe.perfLastFrameCpuMs, 2) && probe.perfLastFrameGc0 == 0 && probe.perfGc0Total == 0,
                "current prelude GC cannot leak into previous completed frame");
            probe.ProductionUpdateTail(0.016f, probe.beginSeconds);
            probe.preludeMs = 0; probe.preludeCollections = 0; probe.UpdateEntry(190, 375, 1);
            Check(probe.perfLastFrameGc0 == 1 && probe.perfGcStalls == 1 && probe.perfGcWithWorkStalls == 1,
                "prelude collection is attributed on the following Begin with its own work");

            probe = Fresh(false); probe.UpdateEntry(7.2, 0, 0); probe.Work(3, "tail");
            probe.logTailMs = 180; probe.allocTailMs = 2;
            probe.ProductionUpdateTail(0.0072f, probe.beginSeconds);
            Check(Near(probe.perfFramePluginMs, 185) && Near(probe.profileFramePhases["epilogue"] * 1000, 182)
                && Near(probe.profilePendingSeconds * 1000, 185), "normal Update tail includes log and allocation-end work");
            probe.profileClock.Seconds += 0.120; probe.LateUpdate();
            Check(Near(probe.perfFramePluginMs, 185), "Update final phase does not capture the following native game gap");
            probe.Begin(320, 0, 0);
            Check(probe.perfStallsAttributed == 1 && probe.logs.Exists(line => line.Contains("epilogue=182.0ms")),
                "tail spike is visible in the matching completed-frame diagnostic");

            probe = Fresh(false); probe.UpdateEntry(7.2, 0, 0); probe.Work(2, "net");
            probe.resetTailMs = 180; probe.allocTailMs = 3;
            probe.ProductionResetTail(0.0072f, probe.beginSeconds);
            Check(Near(probe.perfFramePluginMs, 185) && Near(probe.profileFramePhases["reset"] * 1000, 183)
                && Near(probe.profilePendingSeconds * 1000, 185), "GunSoul early return retains its remaining plugin work");
            Check(probe.allocBegins == 1 && probe.allocEnds == 1, "GunSoul keeps allocation begin and end balanced");

            probe = Fresh(true); GameManager.Available = false; probe.preludeMs = 180;
            probe.UpdateEntry(7.2, 0, 0);
            Check(GameManager.InstanceReads == 0, "menu early return does not access GameManager.Instance");
            Check(probe.profileFramePending && Near(probe.perfFramePluginMs, 180)
                && probe.allocBegins == 0 && probe.allocEnds == 0 && probe.workGovernor.Begins == 0,
                "menu early return closes only the profiling interval it opened");
            probe.preludeMs = 0; probe.UpdateEntry(190, 185, 0);
            Check(probe.perfStallsAttributed == 1 && Near(probe.perfLastFrameCpuMs, 185)
                && GameManager.InstanceReads == 0, "menu frames settle normally without creating a GameManager");
            GameManager.Available = true;
            Console.WriteLine("PRELUDE_SPIKE frame=190.0ms plugin=180.0ms cpu=185.0ms previousCpu=3.0ms otherStalls=0");
            Console.WriteLine("POSTLOAD_FIRST_COMBAT cpu=185.0ms gc=0/1 classification=plugin/gc loadingSamples=0");
            Console.WriteLine("LATE_SINGLETON absent/null/throw loadMarker=preserved measuredWork=preserved");
            Console.WriteLine("UPDATE_EXITS epilogue=182.0ms reset=183.0ms menuInstanceReads=0");
            Console.WriteLine("GHOST_PARTS players=6/4ms companions=8/7ms enemies=8/5ms plugin=30ms reset=PASS disabledClockReads=0");
            Console.WriteLine("SPIKE frame=190.0ms plugin=183.0ms attributed=1 otherStalls=0");
            Console.WriteLine("LATE_SPIKE frame=320.0ms update=3.0ms late=187.0ms plugin=190.0ms gameGap=120.0ms attributed=1 otherStalls=0");
            Console.WriteLine("GC aligned=1 loadTransitions=2 nativeUnityExecution=false");
        }

        public static int Main()
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            try { Run(); Console.WriteLine("PASS: " + checks + " profiler alignment checks"); return 0; }
            catch (Exception error) { Console.WriteLine(error.Message); return 1; }
        }
    }
}
