using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using StreamWriter = DiagnosticWriter;
using Directory = DiagnosticFiles;

public static class DiagnosticFiles
{
    public static readonly Dictionary<string, List<string>> Files = new Dictionary<string, List<string>>();
    public static int TraceCalls, AppendCalls, RootReads, FormatCalls;
    public static void Reset()
    {
        Files.Clear();
        TraceCalls = AppendCalls = RootReads = FormatCalls = 0;
    }
    public static string Format(string format, params object[] arguments)
    {
        FormatCalls++;
        return string.Format(format, arguments);
    }
    public static void CreateDirectory(string path) { }
    public static void AppendAllText(string path, string text)
    {
        AppendCalls++;
        List<string> lines;
        if (!Files.TryGetValue(path, out lines)) Files[path] = lines = new List<string>();
        lines.Add(text);
    }
}

public sealed class DiagnosticWriter : IDisposable
{
    private readonly List<string> lines;
    public DiagnosticWriter(string path, bool append, System.Text.Encoding encoding)
    {
        lines = new List<string>();
        DiagnosticFiles.Files[path] = lines;
    }
    public void WriteLine(string value) { lines.Add(value); }
    public void Dispose() { }
}

namespace UnityEngine
{
    public static class Time
    {
        public static float unscaledTime, realtimeSinceStartup;
        public static float unscaledDeltaTime = 0.016f;
    }
    public static class Application
    {
        public static string dataPath
        {
            get { DiagnosticFiles.RootReads++; return "fixture-game/EtG_Data"; }
        }
    }
    public class Object
    {
        public static PickupObject[] Pickups = new PickupObject[0];
        public static bool FailDiscovery;
        public static T[] FindObjectsOfType<T>()
        {
            if (FailDiscovery) throw new InvalidOperationException("discovery fixture");
            return (T[])(object)Pickups;
        }
    }
    public sealed class Camera { }
    public sealed class GameObject { public bool activeInHierarchy = true; }
    public sealed class Transform { public Position position = new Position(); }
    public sealed class Position
    {
        public int Formats;
        public override string ToString() { Formats++; return "(1,2,3)"; }
        public static explicit operator Vector2(Position position) { return new Vector2(); }
    }
    public struct Vector2 { }
    public static class Mathf { public static int Clamp(int value, int minimum, int maximum) { return Math.Max(minimum, Math.Min(value, maximum)); } }
}

public sealed class GameManager
{
    private static GameManager instance = new GameManager();
    private bool isFoyer, isLoadingLevel;
    public static int DiagnosticReads;
    public static GameManager Instance { get { DiagnosticReads++; return instance; } set { instance = value; } }
    public bool IsFoyer { get { DiagnosticReads++; return isFoyer; } set { isFoyer = value; } }
    public bool IsLoadingLevel { get { DiagnosticReads++; return isLoadingLevel; } set { isLoadingLevel = value; } }
}
public sealed class Sprite { public bool enabled = true; }
public sealed class DebrisObject { public bool HasBeenTriggered = true; }
public class PickupObject
{
    private int pickupObjectId;
    public int PickupIdReads, NameReads;
    public int PickupObjectId { get { PickupIdReads++; return pickupObjectId; } set { pickupObjectId = value; } }
    public GameObject gameObject = new GameObject();
    public Sprite sprite = new Sprite();
    public Transform transform = new Transform();
    public DebrisObject debris = new DebrisObject();
    public string name { get { NameReads++; return "pickup"; } }
    public int GetInstanceID() { return PickupObjectId; }
    public T GetComponent<T>() where T : class { return debris as T; }
}
public sealed class CurrencyPickup : PickupObject { public bool IsMetaCurrency, PreventPickup; public int currencyValue; }
public static class Paths { public static string PluginPath = "fixture-plugins"; }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int checks, failures;
        private readonly List<string> logs = new List<string>();
        private static EtgMultiplayerPlugin Instance;
        private string tag = "test";
        private bool sessionStarted = true, spawningSharedPickup, IsClient;
        private float groundLootSweepTimer;
        private long groundLootSweeps, groundLootSweepAdopted, groundLootSweepErrors;
        public static string groundLootTracePath;
        private static long groundLootTraceLines, groundLootTracePickups;
        private long metaCoinsAdopted;
        private readonly Dictionary<int, int> coinIdByObject = new Dictionary<int, int>();
        private readonly Dictionary<int, int> netPickupsByObject = new Dictionary<int, int>();
        private readonly Dictionary<int, int> pendingLocalDrops = new Dictionary<int, int>();
        private int backfills;
        private void BackfillPersonalLootForLateJoins() { backfills++; }
        private bool RegisterNpcPersonalMimicDrop(PickupObject pickup) { return false; }
        private bool ContainsAnnouncedCoin(int instance) { return false; }
        private int EquipmentKind(PickupObject pickup) { return 1; }
        private int coinObserveEntryLog, coinSpawnsObserved, coinLoadingReads;
        private bool pendingStartSeen;
        private float followLoadTimer = -1f;
        private object clientLoadingFloor, manualPeer;
        private uint nextCoinAnnounceToken = 1;
        private ulong localCoinSourceEventId = 1;
        private const float CoinAnnounceRetrySeconds = 1f;
        private sealed class AnnouncedCoin
        {
            public CurrencyPickup pickup;
            public uint token, ordinal;
            public ulong sourceEventId;
            public ushort pickupObjectId;
            public int amount;
            public float nextAttemptAt;
        }
        private readonly Dictionary<uint, AnnouncedCoin> announcedCoins = new Dictionary<uint, AnnouncedCoin>();
        // Native asset lookup is outside these diagnostic formatting/read counters.
        private int CoinWirePickupId(CurrencyPickup coin) { return coin.PickupObjectId; }
        private bool IsLoadingLevelForCoins() { coinLoadingReads++; return false; }
        private void RegisterHostWorldCoin(CurrencyPickup coin, Vector2 position) { coinIdByObject[coin.GetInstanceID()] = 1; }
        private byte[] BuildCoinAnnounce(AnnouncedCoin announced, CurrencyPickup coin) { return new byte[0]; }
        private void SendWorldPacket(byte[] packet, object peer) { }
        private void ObserveLocalDrop(PickupObject pickup, DebrisObject debris) { netPickupsByObject[pickup.GetInstanceID()] = 1; }
        private void LogBoth(string text) { logs.Add(text); }

        private long allocMarkA, allocMarkB, allocMarkC, allocMarkD;
        private long allocMarkLate = -1, allocMarkPreRender = -1, allocMarkPostRender = -1, allocPrevD = -1;
        private long allocLateSum, allocRenderSum, allocPreRenderSum, allocInRenderSum, allocPostRenderSum;
        private long allocModSum, allocOtherSum, allocPreSum, allocMidSum, allocTailSum, allocFrames, allocNegativeFrames;
        private long aaHookTicks, aaWinCalls, aaWinTicks;
        private int aaHookCalls, aaWinWorstCalls, allocGcPrev = -1, allocGcCount;
        private float aaFrameStartRealtime, aaWinWorstFrameMs, aaWinWorstHookMs;
        private float aaReportAt = 100000f, allocReportAt = 100000f;
        private float allocReportIntervalSeconds = 10f;
        private float allocT0, allocTB, allocTC, allocTD, allocTDprev, allocTLate, allocTPre, allocTPost;
        private float allocTPostFirst = -1f, allocTPostLast = -1f;
        private Camera allocRenderCamera;
        private long heap;
        private bool AllocRecHeavy;
        private float allocRecPrevEngineMs;
        private long allocRecPrevHeapDelta, allocRecPrevMod, allocRecPrevPre, allocRecPrevMid, allocRecPrevTail;
        private long allocRecPrevOther, allocRecPrevRender, allocRecPrevPreR, allocRecPrevInR, allocRecPrevPostR;
        private int allocRecPrevGc;
        private bool allocRecPrevLoading;
        private long AllocNow() { return heap; }
        private bool AllocRecorderLoadingNow() { return GameManager.Instance.IsLoadingLevel; }
        private void GapMark(int phase, object camera) { }
        private void AaReport(float now) { }
        private void AllocReport(float now) { }
        private void LogCacheCensus() { }

        private bool profileEnabled = true, frameSeriesEnabled, perfReportAlways;
        private readonly Stopwatch profileClock = Stopwatch.StartNew();
        private readonly float[] runFrameRing = new float[4096];
        private int runFrameWrite, frameSeriesWrite;
        private long runFrameTotal, runFramesOver100, frameSeriesTotal, frameSeriesDumps;
        private float runFrameNextLog, frameSeriesLastDump;
        private float[] frameSeries;
        private int[] frameEventFrames;
        private string[] frameEventTags;
        private long frameEventTotal;
        private long perfFrameSamples, perfFrameOver50, perfFrameOver100, perfFrameWorkSamples;
        private readonly long[] perfFrameHistogram = new long[96], perfFrameWorkHistogram = new long[96];
        private double perfFrameMaxMs, perfFrameWorkMs, perfFrameWorkMaxMs, perfFrameItemsMs;
        private double perfFrameWorstItemMs, perfSingleItemMaxMs, perfFrameOverBudgetMaxMs;
        private long perfFrameExplainedOver, perfFrameGcOver, perfFrameOverBudgetFrames;
        private int perfFrameItems, perfFrameItemsPeak, perfLastFrameGc0;
        private double perfWindowStart = -1.0;
        private int statsCalls;
        private void LogRunFrameStats() { statsCalls++; }
        private string PerfLine(string label) { return label; }

        __PRODUCT_CONSTANTS__
        __PRODUCT_METHODS__

        private static void Check(bool condition, string group, string name)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine("CHECK|" + (condition ? "PASS" : "FAIL") + "|" + group + "|" + name);
        }

        private static EtgMultiplayerPlugin Fresh()
        {
            DiagnosticFiles.Reset();
            UnityEngine.Object.Pickups = new PickupObject[0];
            UnityEngine.Object.FailDiscovery = false;
            GameManager.Instance = new GameManager();
            groundLootTracePath = null;
            groundLootTraceLines = groundLootTracePickups = 0;
            Time.unscaledTime = Time.realtimeSinceStartup = 1f;
            Instance = new EtgMultiplayerPlugin();
            return Instance;
        }

        private static void TraceTests()
        {
            foreach (string path in new string[] { null, "" })
            {
                EtgMultiplayerPlugin plugin = Fresh();
                groundLootTracePath = path;
                PickupObject pickup = new PickupObject { PickupObjectId = 1 };
                CurrencyPickup coin = new CurrencyPickup { PickupObjectId = 2 };
                UnityEngine.Object.Pickups = new PickupObject[] { pickup, coin };
                plugin.TickGroundLootSweep();
                string label = path == null ? "null" : "empty";
                Check(DiagnosticFiles.AppendCalls == 0 && DiagnosticFiles.RootReads == 0, "trace", label + "-no-output");
                Check(DiagnosticFiles.TraceCalls == 0 && pickup.NameReads == 0 && coin.NameReads == 0
                    && pickup.transform.position.Formats == 0, "trace", label + "-no-format");
                Check(groundLootTraceLines == 0, "trace", label + "-no-budget-consumption");
                Check(plugin.groundLootSweepAdopted == 2 && plugin.netPickupsByObject.Count == 1
                    && plugin.coinIdByObject.Count == 1 && plugin.backfills == 1, "trace", label + "-adoption-preserved");
                plugin = Fresh();
                groundLootTracePath = path;
                plugin.TickGroundLootSweep();
                Check(DiagnosticFiles.TraceCalls == 0, "trace", label + "-empty-sweep-no-summary");
                plugin = Fresh();
                groundLootTracePath = path;
                UnityEngine.Object.FailDiscovery = true;
                plugin.TickGroundLootSweep();
                Check(plugin.groundLootSweepErrors == 1 && plugin.logs.Count == 1
                    && DiagnosticFiles.TraceCalls == 0, "trace", label + "-exception-no-trace");
                plugin = Fresh();
                groundLootTracePath = path;
                SweepTrace("direct");
                Check(DiagnosticFiles.AppendCalls == 0 && groundLootTraceLines == 0,
                    "trace", label + "-direct-sink-disabled");
            }
            EtgMultiplayerPlugin enabled = Fresh();
            groundLootTracePath = "explicit-trace.tsv";
            PickupObject visible = new PickupObject { PickupObjectId = 3 };
            UnityEngine.Object.Pickups = new PickupObject[] { visible };
            enabled.TickGroundLootSweep();
            Check(DiagnosticFiles.TraceCalls == 2 && DiagnosticFiles.AppendCalls == 3
                && groundLootTraceLines == 2 && visible.NameReads == 1, "trace", "enabled-item-and-summary");
            Check(DiagnosticFiles.Files.Count == 1 && DiagnosticFiles.Files.ContainsKey(groundLootTracePath)
                && DiagnosticFiles.Files[groundLootTracePath][0].StartsWith("channel path=explicit-trace.tsv"),
                "trace", "explicit-path-header");
            enabled = Fresh();
            groundLootTracePath = "explicit-trace.tsv";
            groundLootTraceLines = 599;
            PickupObject last = new PickupObject { PickupObjectId = 4 };
            PickupObject after = new PickupObject { PickupObjectId = 5 };
            UnityEngine.Object.Pickups = new PickupObject[] { last, after };
            enabled.TickGroundLootSweep();
            Check(DiagnosticFiles.TraceCalls == 1 && DiagnosticFiles.AppendCalls == 1
                && groundLootTraceLines == 600 && last.NameReads == 1 && after.NameReads == 0,
                "trace", "last-line-skips-next-item-and-summary");
            Check(enabled.groundLootSweepAdopted == 2, "trace", "last-line-preserves-adoption");
            foreach (long used in new long[] { 600, 601 })
            {
                EtgMultiplayerPlugin capped = Fresh();
                groundLootTracePath = "explicit-trace.tsv";
                groundLootTraceLines = used;
                PickupObject pickup = new PickupObject { PickupObjectId = 6 };
                UnityEngine.Object.Pickups = new PickupObject[] { pickup };
                capped.TickGroundLootSweep();
                Check(DiagnosticFiles.TraceCalls == 0 && DiagnosticFiles.AppendCalls == 0
                    && pickup.NameReads == 0 && pickup.transform.position.Formats == 0
                    && groundLootTraceLines == used, "trace", "cap-" + used + "-no-format-or-write");
                Check(capped.groundLootSweepAdopted == 1, "trace", "cap-" + used + "-adoption-preserved");
                SweepTrace("direct");
                Check(DiagnosticFiles.AppendCalls == 0 && groundLootTraceLines == used,
                    "trace", "cap-" + used + "-sink-stops");
            }
        }

        private void AllocationCycle(long late, long preRender, long postRender, long begin)
        {
            heap = late;
            AllocLateProbe();
            if (preRender >= 0) { heap = preRender; AllocCameraPreRender(new Camera()); }
            if (postRender >= 0) { heap = postRender; AllocCameraPostRender(new Camera()); }
            allocMarkA = begin;
            heap = begin + 1024;
            AllocMarkSession();
            heap = begin + 2048;
            AllocMarkTail();
            heap = begin + 3072;
            AllocFrameEnd();
        }

        private static void CurrencyTraceTests()
        {
            foreach (bool live in new[] { false, true })
                foreach (string path in new string[] { null, "", "explicit-coin-trace.tsv" })
                    foreach (long used in new long[] { 0, 599, 600 })
                    {
                        EtgMultiplayerPlugin plugin = Fresh();
                        plugin.sessionStarted = live;
                        plugin.spawningSharedPickup = live;
                        plugin.coinObserveEntryLog = 3;
                        groundLootTracePath = path;
                        groundLootTraceLines = used;
                        CurrencyPickup coin = new CurrencyPickup { PickupObjectId = 42 };
                        GameManager.DiagnosticReads = 0;
                        for (int iteration = 0; iteration < 1000; iteration++) plugin.ObserveWorldCoin(coin);
                        int expected = string.IsNullOrEmpty(path) ? 0 : (int)(600 - used);
                        string label = (live ? "live" : "pre-session") + "-" + (path == null ? "null" : path == "" ? "empty" : "enabled") + "-" + used;
                        Check(DiagnosticFiles.FormatCalls == expected && DiagnosticFiles.TraceCalls == expected,
                            "currency", label + "-format-count");
                        Check(coin.PickupIdReads == expected && plugin.coinLoadingReads == expected
                            && GameManager.DiagnosticReads == expected * 3, "currency", label + "-diagnostic-read-count");
                        Check(groundLootTraceLines == used + expected
                            && DiagnosticFiles.AppendCalls == expected + (expected > 0 && used == 0 ? 1 : 0),
                            "currency", label + "-budget-and-output");
                        Check(plugin.coinSpawnsObserved == 0 && plugin.coinIdByObject.Count == 0 && plugin.logs.Count == 0,
                            "currency", label + "-existing-guard-preserved");
                        if (expected > 0)
                        {
                            List<string> lines = DiagnosticFiles.Files[path];
                            Check(lines[lines.Count - 1].Contains("observe id=42 session=" + (live ? 1 : 0)
                                + " client=0 spawning=" + (live ? 1 : 0) + " loading=0 gm=in-game"),
                                "currency", label + "-trace-content");
                        }
                    }
            EtgMultiplayerPlugin empty = Fresh();
            empty.sessionStarted = false;
            groundLootTracePath = "explicit-coin-trace.tsv";
            GameManager.DiagnosticReads = 0;
            empty.ObserveWorldCoin(null);
            Check(DiagnosticFiles.FormatCalls == 0 && GameManager.DiagnosticReads == 0
                && DiagnosticFiles.TraceCalls == 0, "currency", "null-coin-guard-preserved");
        }

        private static void AllocationTests()
        {
            EtgMultiplayerPlugin plugin = Fresh();
            plugin.AllocationCycle(1024, 3072, 7168, 10240);
            Check(plugin.allocRecPrevPreR == 2048 && plugin.allocRecPrevInR == 4096
                && plugin.allocRecPrevPostR == 3072, "markers", "first-cycle-current-buckets");
            Check(plugin.allocRecPrevMod == 3072 && plugin.allocRecPrevPre == 1024
                && plugin.allocRecPrevMid == 1024 && plugin.allocRecPrevTail == 1024,
                "markers", "update-buckets-preserved");
            Check(plugin.allocMarkPreRender == -1 && plugin.allocMarkPostRender == -1,
                "markers", "first-cycle-reset");
            plugin.AllocationCycle(20480, 25600, 33792, 49152);
            Check(plugin.allocRecPrevPreR == 5120 && plugin.allocRecPrevInR == 8192
                && plugin.allocRecPrevPostR == 15360, "markers", "second-cycle-not-previous-buckets");
            plugin.AllocationCycle(51200, -1, -1, 55296);
            Check(plugin.allocRecPrevPreR == -1 && plugin.allocRecPrevInR == -1
                && plugin.allocRecPrevPostR == -1, "markers", "missing-callbacks-remain-missing");
            plugin.AllocationCycle(60000, 62048, -1, 65000);
            Check(plugin.allocRecPrevPreR == 2048 && plugin.allocRecPrevInR == -1
                && plugin.allocRecPrevPostR == -1, "markers", "pre-only-no-stale-post");
            plugin.AllocationCycle(70000, -1, 73072, 74096);
            Check(plugin.allocRecPrevPreR == -1 && plugin.allocRecPrevInR == -1
                && plugin.allocRecPrevPostR == 1024, "markers", "post-only-no-stale-pre");
            plugin.AllocationCycle(80000, 80000, 80000, 80000);
            Check(plugin.allocRecPrevPreR == 0 && plugin.allocRecPrevInR == 0
                && plugin.allocRecPrevPostR == 0, "markers", "zero-growth-is-observed-zero");
        }

        private static List<string> FrameFile(int dump, bool events)
        {
            return DiagnosticFiles.Files[Path.Combine(Paths.PluginPath, "etgm_logs",
                "frame-series-test-" + dump + (events ? "-events.csv" : ".csv"))];
        }

        private static void FrameTests()
        {
            EtgMultiplayerPlugin plugin = Fresh();
            plugin.frameSeriesEnabled = true;
            for (int frame = 0; frame < FrameSeriesCapacity * 2; frame++)
            {
                if (frame == 0) plugin.MarkFrameEvent("first");
                if (frame == FrameSeriesCapacity - 1) plugin.MarkFrameEvent("first-last");
                if (frame == FrameSeriesCapacity) plugin.MarkFrameEvent("second-first");
                if (frame == FrameSeriesCapacity * 2 - 1) plugin.MarkFrameEvent("second-last");
                plugin.PerfFrame(frame + 1);
            }
            List<string> first = FrameFile(0, false);
            List<string> second = FrameFile(1, false);
            Check(first.Count == FrameSeriesCapacity + 1, "frames", "first-wrap-full-count");
            Check(first[1] == "0,1" && first[first.Count - 1] == (FrameSeriesCapacity - 1) + "," + FrameSeriesCapacity,
                "frames", "first-wrap-first-and-last");
            Check(second.Count == FrameSeriesCapacity + 1 && second[1] == "0," + (FrameSeriesCapacity + 1)
                && second[second.Count - 1] == (FrameSeriesCapacity - 1) + "," + (FrameSeriesCapacity * 2),
                "frames", "second-wrap-count-and-order");
            List<string> firstEvents = FrameFile(0, true);
            List<string> secondEvents = FrameFile(1, true);
            Check(firstEvents.Count == 3 && firstEvents[1] == "0,first"
                && firstEvents[2] == (FrameSeriesCapacity - 1) + ",first-last", "frames", "first-wrap-event-origin");
            Check(secondEvents.Count == 3 && secondEvents[1] == "0,second-first"
                && secondEvents[2] == (FrameSeriesCapacity - 1) + ",second-last", "frames", "second-wrap-event-origin");
            Check(first[0] == "frame,ms" && firstEvents[0] == "frame,event", "frames", "csv-schema-preserved");
            Check(plugin.frameSeriesTotal == FrameSeriesCapacity * 2 && plugin.frameSeriesWrite == 0
                && plugin.frameSeriesDumps == 2, "frames", "two-wrap-counters");
            Time.unscaledTime = 16f;
            plugin.PerfFrame(FrameSeriesCapacity * 2 + 1);
            List<string> periodic = FrameFile(2, false);
            Check(periodic.Count == FrameSeriesCapacity + 1 && periodic[1] == "0," + (FrameSeriesCapacity + 2)
                && periodic[periodic.Count - 1] == (FrameSeriesCapacity - 1) + "," + (FrameSeriesCapacity * 2 + 1),
                "frames", "periodic-after-wrap-still-full-ring");
            plugin = Fresh();
            plugin.frameSeriesEnabled = true;
            Time.unscaledTime = 100f;
            plugin.PerfFrame(10);
            Time.unscaledTime = 114f;
            plugin.PerfFrame(11);
            Check(plugin.frameSeriesDumps == 0, "frames", "periodic-not-early");
            Time.unscaledTime = 115f;
            plugin.PerfFrame(12);
            Time.unscaledTime = 130f;
            plugin.PerfFrame(13);
            Check(plugin.frameSeriesDumps == 2 && plugin.statsCalls == 2
                && FrameFile(0, false).Count == 4 && FrameFile(1, false).Count == 5,
                "frames", "periodic-cadence-and-full-export-preserved");
            plugin = Fresh();
            plugin.frameSeriesEnabled = true;
            for (int frame = 0; frame < FrameSeriesCapacity - 1; frame++) plugin.PerfFrame(16);
            Time.unscaledTime = 16f;
            plugin.PerfFrame(17);
            Check(plugin.frameSeriesDumps == 2 && FrameFile(0, false).Count == FrameSeriesCapacity + 1
                && FrameFile(1, false).Count == FrameSeriesCapacity + 1,
                "frames", "wrap-and-periodic-same-frame-preserved");
            plugin = Fresh();
            plugin.PerfFrame(16);
            Check(plugin.frameSeriesTotal == 0 && DiagnosticFiles.Files.Count == 0,
                "frames", "disabled-series-stays-off");
        }

        public static int Main(string[] arguments)
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            if (arguments.Length > 0 && arguments[0] == "--currency-only") CurrencyTraceTests();
            else
            {
                TraceTests();
                AllocationTests();
                FrameTests();
            }
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
