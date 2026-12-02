#requires -Version 7.0
param([Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$outputPath = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $outputPath) { throw 'Use a fresh output directory.' }
$null = New-Item -ItemType Directory -Path $outputPath
$mod = [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerMod.cs'))
$names = 'LogBoth', 'LogCritical', 'WriteFileLog', 'TickFileLog', 'FlushFileLog', 'DisableFileLog', 'CloseFileLog', 'TickLog', 'LogStatusSample'
$methods = foreach ($name in $names) {
    $match = [regex]::Match($mod, '(?ms)^        private void ' + $name + '\([^\r\n]*\)\r?\n        \{.*?^        \}')
    if (-not $match.Success) { throw "Missing product logging method: $name" }
    $match.Value
}
$fields = [regex]::Matches($mod, '(?m)^        private (?:const )?\w+ (?:fileLog\w*|FileLog\w*|verboseLogs|logAccumulator|lastLoggedLink|lastLoggedPeerCount)\b[^;]*;')
$statusLog = [regex]::Match($mod, '(?ms)^        private struct StatusLogSample\r?\n        \{.*?^        \}')
if (-not $statusLog.Success) { throw 'Missing product status log state' }
Add-Type -TypeDefinition @"
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

public sealed class Batch1LogProbe
{
    private sealed class CountedFile : FileStream
    {
        internal int Flushes, Writes;
        internal CountedFile(string path) : base(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read) { }
        public override void Flush() { Flushes++; base.Flush(); }
        public override void Write(byte[] buffer, int offset, int length) { Writes++; base.Write(buffer, offset, length); }
    }

    private sealed class CountedMemory : MemoryStream
    {
        internal int Flushes;
        internal bool Fault;
        public override void Flush()
        {
            Flushes++;
            if (Fault) throw new IOException("test flush failed");
        }
    }

    private sealed class Sink
    {
        internal int Infos, Errors, Warnings;
        public void LogInfo(string message) { Infos++; }
        public void LogError(string message) { Errors++; }
        public void LogWarning(string message) { Warnings++; }
    }

    private sealed class Interval { internal float Value = 5f; }
    private readonly Interval cfgLogInterval = new Interval();
    private readonly Sink Log = new Sink();
    private readonly System.Collections.Generic.List<int> peers = new System.Collections.Generic.List<int>();
    private enum LinkState { Listening, Connected }
    private readonly string tag = "test";
    private LinkState link = LinkState.Listening;
    private bool perfReportAlways;
    private int profileLogs, snapshots;
    private static int checks;
    private void ProfileLog() { profileLogs++; }
    private string DescribePeerLinks() { return "-"; }
    private void LogDiagnosticSnapshot() { snapshots++; }
$($fields.Value -join "`n")
$($statusLog.Value)
$($methods -join "`n")

    private static void Check(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException(name);
        checks++;
    }

    private static string Text(CountedMemory memory) { return Encoding.UTF8.GetString(memory.ToArray()); }

    public static void Test()
    {
        var memory = new CountedMemory();
        var probe = new Batch1LogProbe { fileLog = new StreamWriter(memory, new UTF8Encoding(false), FileLogBufferSize, true), verboseLogs = false };
        probe.TickFileLog(50f);
        Check(memory.Flushes == 0, "idle does not flush");
        probe.LogBoth("normal 中文");
        probe.TickFileLog(0.75f);
        Check(memory.Flushes == 0 && Text(memory).Length == 0, "normal line buffered");
        probe.TickFileLog(0.25f);
        Check(memory.Flushes == 1 && Regex.IsMatch(Text(memory), @"^\d{2}:\d{2}:\d{2}\.\d{3} normal 中文\r?\n$"), "periodic flush preserves legacy format");
        probe.LogBoth("before exception");
        probe.LogCritical("critical exception");
        Check(memory.Flushes == 2 && Regex.IsMatch(Text(memory), @"before exception\r?\n[^\n]+critical exception\r?\n$"), "critical flush includes earlier lines in order");
        Check(probe.Log.Infos == 2 && probe.Log.Errors == 1 && probe.profileLogs == 3, "logger sinks and profiler counts");
        probe.LogBoth("pending at exit");
        probe.CloseFileLog("transport closed. rx=12, tx=34");
        Check(probe.fileLog == null && Regex.IsMatch(Text(memory), @"pending at exit\r?\n[^\n]+transport closed\. rx=12, tx=34\r?\n$"), "close drains pending lines and footer");
        probe.CloseFileLog("not written again");
        Check(!Text(memory).Contains("not written again"), "close does not duplicate footer");

        var failure = new CountedMemory { Fault = true };
        probe.fileLog = new StreamWriter(failure, new UTF8Encoding(false), FileLogBufferSize, true);
        probe.LogBoth("pending before failure");
        probe.TickFileLog(FileLogFlushSeconds);
        probe.LogBoth("still goes to BepInEx");
        Check(probe.fileLog == null && probe.Log.Warnings == 1 && probe.Log.Infos == 5, "periodic I/O failure disables only the file sink");

        probe.TickLog(0f);
        Check(probe.snapshots == 0 && probe.Log.Infos == 6, "quiet mode still emits LINK");
        probe.TickLog(5f);
        Check(probe.Log.Infos == 6, "quiet LINK cadence");
        probe.verboseLogs = true;
        probe.TickLog(25f);
        probe.TickLog(5f);
        Check(probe.snapshots == 2 && probe.Log.Infos == 8, "verbose mode restores snapshots at Debug.LogInterval");
        probe.verboseLogs = false;
        probe.perfReportAlways = true;
        probe.TickLog(5f);
        Check(probe.snapshots == 3, "existing performance flag still requests detailed snapshots");
        var quiet = new Batch1LogProbe { verboseLogs = false };
        var connection = new Batch1LogProbe();
        connection.TickLog(0f);
        connection.peers.Add(1);
        connection.TickLog(0.1f);
        connection.link = LinkState.Connected;
        connection.TickLog(0.1f);
        connection.TickLog(29.9f);
        Check(connection.Log.Infos == 3, "quiet LINK emits peer count and link transitions before the heartbeat");
        connection.TickLog(0.2f);
        Check(connection.Log.Infos == 4 && connection.snapshots == 0, "stable quiet link retains its heartbeat");
        var idle = new StatusLogSample();
        var other = new StatusLogSample();
        quiet.LogStatusSample(ref idle, "idle", 0f, true);
        quiet.LogStatusSample(ref idle, "idle", 119f, true);
        Check(quiet.Log.Infos == 1, "only identical eligible samples are coalesced");
        quiet.LogStatusSample(ref other, "idle", 119f, true);
        quiet.LogStatusSample(ref idle, "idle", 120f, true);
        Check(quiet.Log.Infos == 3, "sample sources are independent and unchanged status has a heartbeat");
        quiet.LogStatusSample(ref idle, "new state", 121f, true);
        quiet.LogStatusSample(ref idle, "idle", 122f, true);
        Check(quiet.Log.Infos == 5, "both changed and recurring state are emitted immediately at the next sample");
        quiet.LogStatusSample(ref idle, "idle", 123f, false);
        quiet.LogStatusSample(ref idle, "idle", 124f, false);
        Check(quiet.Log.Infos == 7, "active or fault-bearing samples bypass coalescing");
        quiet.verboseLogs = true;
        quiet.LogStatusSample(ref idle, "idle", 125f, true);
        quiet.LogStatusSample(ref idle, "idle", 126f, true);
        Check(quiet.Log.Infos == 9, "verbose retains every sample");
        Console.WriteLine("BATCH1_LOG_TESTS checks=" + checks);
    }

    private static long[] Measure(string path, bool buffered, int count)
    {
        const string payload = "[bench] 同一条消息 slot=1 floor=3 id=1234 kind=9 state=ready sequence=181001 max=47ms";
        using (var file = new CountedFile(path))
        {
            var writer = buffered ? new StreamWriter(file, Encoding.UTF8, FileLogBufferSize, true)
                : new StreamWriter(file, Encoding.UTF8, 1024, true) { AutoFlush = true };
            var probe = new Batch1LogProbe { fileLog = writer };
            file.Flushes = 0;
            file.Writes = 0;
            long start = Stopwatch.GetTimestamp();
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            for (int index = 0; index < count; index++)
            {
                if (buffered)
                {
                    probe.WriteFileLog(payload, false);
                    probe.TickFileLog(0.001f);
                }
                else writer.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff") + " " + payload);
            }
            writer.Flush();
            long delta = GC.GetAllocatedBytesForCurrentThread() - allocated;
            long elapsed = Stopwatch.GetTimestamp() - start;
            return new[] { delta, (long)file.Flushes, file.Writes, file.Length, elapsed };
        }
    }

    public static void Bench(string directory)
    {
        string legacyPath = Path.Combine(directory, "legacy.log");
        string bufferedPath = Path.Combine(directory, "buffered.log");
        CountedMemory warm = new CountedMemory();
        var probe = new Batch1LogProbe { fileLog = new StreamWriter(warm) };
        probe.WriteFileLog("warm", true);
        const int count = 50000;
        try
        {
            long[] legacy = Measure(legacyPath, false, count);
            long[] buffered = Measure(bufferedPath, true, count);
            Check(legacy[3] == buffered[3] && File.ReadLines(bufferedPath).Count() == count, "bench output size and line count match");
            Check(buffered[1] < legacy[1] && buffered[2] < legacy[2], "buffered stream batches actual file I/O calls");
            Check(buffered[0] < legacy[0], "timestamp write allocates less");
            Console.WriteLine("BATCH1_LOG_BENCH rows=" + count + " memBytes=" + legacy[0] + "->" + buffered[0]
                + " streamFlushes=" + legacy[1] + "->" + buffered[1] + " streamWrites=" + legacy[2] + "->" + buffered[2]
                + " outputBytes=" + buffered[3] + " elapsedMs=" + (legacy[4] * 1000.0 / Stopwatch.Frequency).ToString("F2", CultureInfo.InvariantCulture)
                + "->" + (buffered[4] * 1000.0 / Stopwatch.Frequency).ToString("F2", CultureInfo.InvariantCulture)
                + " checks=" + checks);
        }
        finally { File.Delete(legacyPath); File.Delete(bufferedPath); }
    }
}
"@
[Batch1LogProbe]::Test()
[Batch1LogProbe]::Bench($outputPath)

$profiler = [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerProfiler.cs'))
$alloc = [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerAllocAttribution.cs'))
foreach ($guard in @(
    @($profiler, 'if \(profileFrames > 0 && profileFrameMaxMs > 22\.0\) Report\(window\);'),
    @($alloc, 'LogBoth\("ALLOC-ATTR role='),
    @($mod, 'if \(handleMs > 20\.0 && Time\.unscaledTime - slowPacketLogAt > 1\.0f\)'),
    @($mod, 'OnApplicationQuit\(\)\s*\{\s*FlushFileLog\(\);'),
    @($mod, 'CloseFileLog\("transport closed\. rx='),
    @($mod, 'LogCritical\("Death-descriptor hooks failed: '),
    @($mod, 'LogCritical\("Combat hooks failed: '),
    @($mod, 'LogCritical\("Start load failed: '),
    @($mod, 'LogCritical\("Follow load failed: '),
    @($mod, 'string.Compare\(a, "-etgm-verbose-logs", true\) == 0\)\s*\{\s*verboseLogs = true;')
)) {
    if ($guard[0] -cnotmatch $guard[1]) { throw "Missing diagnostic wiring: $($guard[1])" }
}
foreach ($runnerName in 'run_boss_restore_fixture.ps1', 'run_four_player.ps1', 'run_r1_dungeon.ps1') {
    $runner = [IO.File]::ReadAllText((Join-Path $PSScriptRoot $runnerName))
    if ($runner -cnotmatch "'-etgm-tag',\s*\`$[Rr]ole,\s*'-etgm-verbose-logs'") {
        throw "Verbose product log argument missing: $runnerName"
    }
}
Write-Output 'BATCH1_LOG_WIRING PASS'
