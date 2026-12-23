#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $PSScriptRoot 'helpers/GameplayOfflineCompilation.ps1')
$units = Get-H2UnitIndex (Join-Path $root 'src')
function Get-ProductMember([string]$File, [string]$Name, [string]$Owner = 'EtgMultiplayerPlugin') {
    $rootNode = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        [IO.File]::ReadAllText($units.get_Item("$File.cs"))).GetRoot()
    $type = @($rootNode.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Owner })
    if ($type.Count -ne 1) { throw "Expected one $Owner in $File" }
    $member = @($type[0].Members | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { $Name -cin $_.Declaration.Variables.Identifier.ValueText }
        else { $_.Identifier.ValueText -ceq $Name }
    })
    if ($member.Count -ne 1) { throw "Missing or ambiguous member: $Owner.$Name" }
    $member[0].ToString()
}
$audio = Get-ProductMember 'EtgMultiplayerAllocAttribution' 'AaReport' 'FrameAllocationAttribution'
$generation = Get-ProductMember 'EtgMultiplayerLayoutBarrier' 'TickGenerationDiag'
$goop = Get-ProductMember 'EtgMultiplayerGoopBaseline' 'GoopBaselineLogInstallSamples'
$stats = Get-ProductMember 'EtgMultiplayerStats' 'LogPlayerStatsWindow' 'PlayerStatsReplication'
$statsHost = 'EtgMultiplayerMinimapDockDrop'
$statsForward = Get-ProductMember $statsHost 'LogPlayerStatsWindow'
$statsPort = foreach ($name in 'owner','StatsPort','statsLocalState','statsTable','verboseLogs','perfReportAlways',
    'MeterDiagnosticState','DescribeMeterAuthority','LogBoth') { Get-ProductMember $statsHost $name 'StatsPort' }
$death = (Get-ProductMember 'EtgMultiplayerCombat' 'NoteEnemyDeathCredit') + "`n" +
    (Get-ProductMember 'EtgMultiplayerCombat' 'RecordEnemyRoomDeath') + "`n" +
    (Get-ProductMember 'EtgMultiplayerCombat' 'RecordRoomKill')

$progressRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    [IO.File]::ReadAllText($units['EtgMultiplayerCombatReplicationProgressCore.cs'])).GetRoot()
$progressCore = @($progressRoot.DescendantNodes() | Where-Object { $_.Identifier.ValueText -ceq 'CombatReplicationProgressCore' })
if ($progressCore.Count -ne 1) { throw 'Expected one combat progress core' }
# Observe every invocation, but leave the real dirty-timer update intact.
$dirty = 'combatProgress.MarkStatsBroadcastDirty();'
if ([regex]::Matches($death,[regex]::Escape($dirty)).Count -ne 1) { throw 'Unexpected dirty-mark call count' }
$death = $death.Replace($dirty, $dirty + ' dirtyStats++;')

Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Text;
using EtgMultiplayerPlugin = QuietWindowsProbe;
using CombatReplicationProgressCore = QuietWindowsProjection.CombatReplicationProgressCore;

namespace QuietWindowsProjection {
$($progressCore[0].ToString())
}
public sealed class QuietWindowsProbe
{
    private bool verboseLogs, perfReportAlways, IsClient;
    private readonly List<string> lines = new List<string>();
    private void LogBoth(string message) { lines.Add(message); }
    private int Count(string prefix) { return lines.FindAll(line => line.StartsWith(prefix, StringComparison.Ordinal)).Count; }
    private static int checks;
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new InvalidOperationException(label);
        checks++;
    }

    private float aaReportAt, aaNextIdleReportAt, aaWinWorstFrameMs, aaWinWorstHookMs;
    private int allocFrames = 600, aaWinWorstCalls;
    private long aaWinCalls, aaWinTicks;
$audio

    private sealed class FloorDescriptor { public int generation = 3, seed = 25; public string scene = "test"; }
    private static class Time { public static float unscaledTime; }
    private const int GenDiagMaxDistinct = 600, GenDiagPerLine = 24;
    private readonly List<string> genDiagOrder = new List<string>();
    private readonly Dictionary<string, string> genDiagSeen = new Dictionary<string, string>();
    private readonly string genDiagFlow = "test", genDiagInputs = "test";
    private bool genDiagOpen = true, floorReady;
    private int genDiagFloor = 3, genDiagCalls = 20, captured;
    private uint genDiagSeqHash = 123, layoutHash;
    private float genDiagOpenedAt;
    private FloorDescriptor currentFloorDescriptor = new FloorDescriptor();
    private bool NativeFloorReady(FloorDescriptor floor) { return floorReady; }
    private bool IsHostOrClientLoading() { return !floorReady; }
    private uint LocalLayoutHash() { return layoutHash; }
    private void CaptureHostGenAuthoritySnapshot(int floor, Dictionary<string, string> values, string inputs) { captured = values.Count; }
$generation

    private const int GoopBaselineInstallSampleLogs = 32, GoopBaselineInstallBuckets = 2;
    private int goopInstallSampleCount = 4, clientGoopBaselineId = 7, goopInstallGcFrames = 1, goopInstallBudgetOvershoots = 2;
    private readonly float[] goopInstallSampleMs = { 1f, 5f, 0.5f, 2f }, goopInstallSampleSort = new float[4];
    private readonly int[] goopInstallSampleFrame = { 101, 102, 103, 104 }, goopInstallSampleBatches = { 1, 1, 1, 1 },
        goopInstallSampleCells = { 16, 16, 16, 16 }, goopInstallSampleExtras = { 0, 0, 0, 0 },
        goopInstallRunBuckets = { 0, 0 }, goopInstallClaimBuckets = { 3, 1 };
    private readonly byte[] goopInstallSampleGc = { 0, 0, 1, 0 };
$goop

    internal sealed class PlayerStatsTable { public int Revision = 1; public long Rejections = 0; }
    private readonly PlayerStatsTable statsTable = new PlayerStatsTable();
    private readonly StatsLocalState statsLocalState = new StatsLocalState();
    private int meterRevision, stealthSlots;
    private long meterFaults;
    internal sealed class StatsLocalState
    {
        public float statsDiagRepeatAt;
        public int statsDiagRevision, statsDiagMeterRevision, statsDiagStealthSlots;
        public long statsDiagFaults, statsDiagMeterFaults;
        public long statsRejected, statsSlotMismatch = 0, statsSnapshotRejected = 0, statsSelfDrift = 0,
            statsCollectFailed = 0, statsNonFinite = 0, statsResendsQueued = 0;
    }
    private int MeterDiagnosticState(out long faults, out int stealth)
    { faults = meterFaults; stealth = stealthSlots; return meterRevision; }
    private string DescribeMeterAuthority() { return "revision=" + meterRevision; }
    internal struct StatsPort {
$($statsPort -join [Environment]::NewLine)
    }
    private static class PlayerStatsReplication {
        // Keep the deterministic formatting seam; the production gate decides when to call it.
        private static string DescribePlayerStatsAuthority(StatsPort port) { return "faults=" + port.statsLocalState.statsRejected; }
$stats
    }
$statsForward

    private sealed class HealthHaver
    {
        public bool IsDead = true, IsBoss;
        public string room = "floor-room";
        public int GetInstanceID() { return 31; }
    }
    private sealed class Actor { public HealthHaver healthHaver; }
    private sealed class EnemyState
    {
        public Actor actor;
        public int floor = 1;
        public Guid deathParticipant;
        public bool deathObserved, roomDeathRecorded;
    }
    private sealed class DamageObservation
    {
        public string source;
        public EnemyState enemy;
        public Guid participantId;
        public bool wasDead = false;
        public int slot = 0;
    }
    private sealed class PlayerRunStats { public int kills, revision; public bool retired = false; }
    private sealed class RoomLedgerEntry { public int kills, bosses; }
    private sealed class RoomLedgerShare { public int kills, bosses; }
    private const int MaxPeers = 3;
    private readonly bool hosting = true, sessionStarted = true, settlementFinalized = false;
    private readonly int hostFloorCounter = 1;
    internal sealed class PendingEnemyHit {}
    private readonly CombatReplicationProgressCore combatProgress = new CombatReplicationProgressCore();
    private uint statsRevision { get { return combatProgress.StatsRevision; } }
    private int roomLedgerEvents, dirtyStats;
    private bool statsRetiredDirty;
    private readonly PlayerRunStats credited = new PlayerRunStats();
    private readonly RoomLedgerEntry roomLedger = new RoomLedgerEntry();
    private readonly RoomLedgerShare roomShare = new RoomLedgerShare();
    private readonly Dictionary<int, HealthHaver> recordedRoomDeathBodies = new Dictionary<int, HealthHaver>();
    private readonly Dictionary<HealthHaver, Guid> nativeCombatDeathOwners = new Dictionary<HealthHaver, Guid>();
    private int recordedRoomDeathFloor = -1;
    private EnemyState enemyState;
    private readonly Guid identity = new Guid("04d40a1e-b13d-4103-bc35-f0bbac71fcc6");
    private Guid ParticipantForSlot(int slot) { return identity; }
    private PlayerRunStats GetRunStats(int slot) { return credited; }
    private PlayerRunStats FindRecordedParticipant(Guid who) { return who == identity ? credited : null; }
    private bool TryFindEnemy(HealthHaver health, out int id, out EnemyState enemy) { id = 31; enemy = enemyState; return true; }
    private static string RoomLedgerKey(HealthHaver health) { return health.room; }
    private RoomLedgerEntry RoomLedgerFor(string room) { return roomLedger; }
    private RoomLedgerShare RoomShareFor(PlayerRunStats killer, string room) { return roomShare; }
$death

    private static QuietWindowsProbe RecordDeath(bool verbose, bool boss, bool participant, string room)
    {
        var probe = new QuietWindowsProbe { verboseLogs = verbose };
        var health = new HealthHaver { IsBoss = boss, room = room };
        probe.enemyState = new EnemyState { actor = new Actor { healthHaver = health } };
        probe.NoteEnemyDeathCredit(health, new DamageObservation { enemy = probe.enemyState, source = "test",
            participantId = participant ? probe.identity : Guid.Empty });
        Check(probe.enemyState.deathObserved && probe.enemyState.roomDeathRecorded && !probe.statsRetiredDirty, "death ledgers still mark the body");
        return probe;
    }

    private static QuietWindowsProbe Generate(bool ready, uint layout, bool verbose, int reads)
    {
        var probe = new QuietWindowsProbe { floorReady = ready, layoutHash = layout, verboseLogs = verbose, genDiagOpenedAt = 0f };
        Time.unscaledTime = 200f;
        for (int index = 0; index < reads; index++) probe.genDiagOrder.Add("read=" + index);
        probe.genDiagSeen.Add("read", "1");
        probe.TickGenerationDiag();
        Check(!probe.genDiagOpen && probe.genDiagSeen.Count == 0 && probe.genDiagOrder.Count == 0, "generation window still closes and clears");
        return probe;
    }

    public static void Run()
    {
        var audioProbe = new QuietWindowsProbe();
        audioProbe.AaReport(10f);
        audioProbe.aaWinWorstFrameMs = 80f;
        audioProbe.AaReport(20f);
        Check(audioProbe.Count("AUDIO-HOOK ") == 1 && audioProbe.aaWinWorstFrameMs == 0f && audioProbe.aaReportAt == 20f,
            "idle audio skips text but still retires the original window");
        audioProbe.AaReport(130f);
        Check(audioProbe.Count("AUDIO-HOOK ") == 2, "first and periodic idle audio snapshots remain");
        audioProbe.aaWinCalls = 2;
        audioProbe.aaWinTicks = 100;
        audioProbe.aaWinWorstCalls = 2;
        audioProbe.aaWinWorstHookMs = 0.2f;
        audioProbe.AaReport(140f);
        audioProbe.AaReport(150f);
        Check(audioProbe.lines[2].Contains(" calls=2 ") && audioProbe.lines[3].Contains(" calls=0 "), "activity and return to idle remain observable");
        audioProbe.perfReportAlways = true;
        audioProbe.AaReport(160f);
        Check(audioProbe.Count("AUDIO-HOOK ") == 5, "perf mode keeps idle audio samples");

        QuietWindowsProbe ready = Generate(true, 123, false, 25);
        Check(ready.Count("GEN-DIAG ") == 1 && ready.Count("GEN-READS ") == 0 && ready.captured == 1
            && ready.lines[0].EndsWith(" inputs=[test] detail=omitted", StringComparison.Ordinal),
            "successful quiet generation marks omitted detail and keeps authority");
        QuietWindowsProbe failed = Generate(false, 0, false, 25);
        Check(failed.lines[0].Contains("closed=timeout") && !failed.lines[0].Contains("detail=omitted")
            && failed.Count("GEN-READS ") == 2, "timeout keeps detail without omission marker");
        QuietWindowsProbe missingLayout = Generate(true, 0, false, 1);
        Check(!missingLayout.lines[0].Contains("detail=omitted") && missingLayout.Count("GEN-READS ") == 1,
            "missing layout keeps detail without omission marker");
        QuietWindowsProbe capped = Generate(true, 123, false, GenDiagMaxDistinct);
        Check(!capped.lines[0].Contains("detail=omitted") && capped.Count("GEN-READS ") == 25,
            "capped generation keeps detail without omission marker");
        QuietWindowsProbe verbose = Generate(true, 123, true, 25);
        Check(!verbose.lines[0].Contains("detail=omitted") && verbose.Count("GEN-READS ") == 2,
            "verbose generation keeps the original summary and detail format");

        var goopProbe = new QuietWindowsProbe { IsClient = true };
        goopProbe.GoopBaselineLogInstallSamples();
        Check(goopProbe.Count("Goop baseline 7 install frames:") == 1 && goopProbe.Count("Goop baseline 7 install frame ") == 2,
            "quiet goop keeps the full summary plus slow and GC samples");
        Check(goopProbe.lines[1].Contains("frame 102:") && goopProbe.lines[2].Contains("frame 103:") && goopProbe.goopInstallRunBuckets[0] == 3,
            "threshold, GC and aggregate sampling remain unchanged");
        goopProbe.verboseLogs = true;
        goopProbe.lines.Clear();
        goopProbe.GoopBaselineLogInstallSamples();
        Check(goopProbe.Count("Goop baseline 7 install frame ") == 4, "verbose goop preserves normal detail");

        var statsProbe = new QuietWindowsProbe();
        statsProbe.LogPlayerStatsWindow(0f);
        statsProbe.LogPlayerStatsWindow(5f);
        Check(statsProbe.Count("stats ") == 1, "unchanged stats window does not format or emit again");
        statsProbe.LogPlayerStatsWindow(60f);
        statsProbe.statsTable.Revision++;
        statsProbe.LogPlayerStatsWindow(65f);
        statsProbe.meterRevision++;
        statsProbe.LogPlayerStatsWindow(70f);
        statsProbe.stealthSlots++;
        statsProbe.LogPlayerStatsWindow(75f);
        Check(statsProbe.Count("stats ") == 5, "periodic stats, both revisions and stealth transitions remain observable");
        statsProbe.statsLocalState.statsRejected++;
        statsProbe.LogPlayerStatsWindow(80f);
        statsProbe.meterFaults++;
        statsProbe.LogPlayerStatsWindow(85f);
        Check(statsProbe.Count("stats ") == 7 && statsProbe.lines[5].Contains("faults=1"), "new failures report at next window");
        statsProbe.verboseLogs = true;
        statsProbe.LogPlayerStatsWindow(90f);
        Check(statsProbe.Count("stats ") == 8, "verbose stats preserves original cadence");

        QuietWindowsProbe routine = RecordDeath(false, false, true, "floor-room");
        Check(routine.lines.Count == 0 && routine.credited.kills == 1 && routine.roomShare.kills == 1
            && routine.roomLedgerEvents == 1 && routine.dirtyStats == 1 && routine.statsRevision == 2,
            "quiet successful death suppresses only its two debug lines");
        Check(RecordDeath(true, false, true, "floor-room").lines.Count == 2, "verbose keeps both original receipts");
        Check(RecordDeath(false, true, true, "floor-room").lines.Count == 2, "default keeps boss receipts");
        Check(RecordDeath(false, false, false, "floor-room").lines.Count == 2, "default keeps uncredited receipts");
        Check(RecordDeath(false, false, true, "").Count("STATS-ROOM-DEATH ") == 1, "default keeps missing-room receipt");
        Console.WriteLine("QUIET_WINDOWS checks=" + checks + " failures=0");
    }
}
"@
[QuietWindowsProbe]::Run()
