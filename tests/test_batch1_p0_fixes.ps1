#requires -Version 7.0
param(
    [string]$SourceDirectory = ''
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }

$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path

foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $PSHOME $name)
}

function Parse-CSharp5([string]$text) {
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
        [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text, $options)
    $errors = @($tree.GetDiagnostics() | Where-Object { $_.Severity -eq 'Error' })
    if ($errors.Count) { throw ('C# 5 parse error: ' + ($errors -join '; ')) }
    return $tree.GetRoot()
}

function Get-UniqueMethod($root, [string]$name) {
    $methods = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
    })
    if ($methods.Count -ne 1) { throw "Expected unique method '$name', got $($methods.Count)." }
    return $methods[0]
}

function Assert-Bug001([string]$modText, [string]$statusText) {
    $modRoot = Parse-CSharp5 $modText
    $clear = Get-UniqueMethod $modRoot 'ClearEnemies'
    $body = $clear.Body.ToString()
    $resetIndex = $body.IndexOf('ResetEnemyStatusState();', [StringComparison]::Ordinal)
    $clientDestroyIndex = $body.IndexOf('if (IsClient)', [StringComparison]::Ordinal)
    $statesClearIndex = $body.IndexOf('enemyStates.Clear();', [StringComparison]::Ordinal)
    if ($resetIndex -lt 0 -or $clientDestroyIndex -lt 0 -or $statesClearIndex -lt 0) {
        throw 'BUG001_ANCHOR_MISSING'
    }
    if (-not ($resetIndex -lt $clientDestroyIndex -and $resetIndex -lt $statesClearIndex)) {
        throw "BUG001_ORDER_VIOLATION: reset=$resetIndex clientDestroy=$clientDestroyIndex statesClear=$statesClearIndex"
    }

    $statusRoot = Parse-CSharp5 $statusText
    foreach ($methodName in @('SyncEnemyStatusVfx', 'DropEnemyStatusVfx')) {
        $method = Get-UniqueMethod $statusRoot $methodName
        $mBody = $method.Body.ToString()
        $detach = 'entry.stunVfx.transform.parent = null;'
        $despawn = 'SpawnManager.Despawn(entry.stunVfx);'
        $detachIndex = $mBody.IndexOf($detach, [StringComparison]::Ordinal)
        $despawnIndex = $mBody.IndexOf($despawn, [StringComparison]::Ordinal)
        if ($detachIndex -lt 0 -or $despawnIndex -lt 0 -or $detachIndex -ge $despawnIndex) {
            throw "BUG001_DETACH_MISSING: $methodName detach=$detachIndex despawn=$despawnIndex"
        }
    }
}

$modText = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerMod.cs'))
$statusText = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerEnemyStatus.cs'))
Assert-Bug001 $modText $statusText
Write-Output 'PASS bug001-clear-enemies-order-and-stun-vfx-detach'

# Negative controls for BUG-001
$revertedOrder = $modText.Replace('ResetEnemyStatusState();', '')
$revertedOrder = $revertedOrder.Replace('ResetCorpseState("floor or session reset");',
    "ResetCorpseState(`"floor or session reset`");`n            ResetEnemyStatusState();")
$caught = $false
try { Assert-Bug001 $revertedOrder $statusText } catch { $caught = $true }
if (-not $caught) { throw 'BUG001_NEG_CONTROL_ORDER_NOT_CAUGHT' }

foreach ($methodName in @('SyncEnemyStatusVfx', 'DropEnemyStatusVfx')) {
    $mNode = Get-UniqueMethod (Parse-CSharp5 $statusText) $methodName
    $mutatedMethod = $mNode.ToFullString().Replace('entry.stunVfx.transform.parent = null;', '')
    $mutatedStatus = $statusText.Replace($mNode.ToFullString(), $mutatedMethod)
    $caughtDetach = $false
    try { Assert-Bug001 $modText $mutatedStatus } catch { $caughtDetach = $true }
    if (-not $caughtDetach) { throw "BUG001_NEG_CONTROL_DETACH_NOT_CAUGHT: $methodName" }
}
Write-Output 'PASS bug001-negative-controls'

# Executable CLR regression for BUG-005
$continuationText = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerHostContinuation.cs'))
$continuationRoot = Parse-CSharp5 $continuationText
$beginMethod = (Get-UniqueMethod $continuationRoot 'BeginHostContinuation').ToFullString()

$scratch = Join-Path ([IO.Path]::GetTempPath()) ('etgm-b1-p0-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $scratch
try {
    $harness = @'
using System;
using System.Collections.Generic;

public static class SaveManager
{
    public enum SaveSlot { A, B, C, D }
    public static SaveSlot CurrentSaveSlot = SaveSlot.A;
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private enum LinkState { Idle, Listening }
        private enum SteamBackendKind { Sockets, Legacy }
        private sealed class FloorDescriptor { public int generation; public string scene = "tt_castle"; public uint epoch; }
        private sealed class PlayerVitals { public string equipText = ""; }
        private sealed class CheckpointPlayer
        {
            public Guid identity;
            public SaveManager.SaveSlot nativeSaveSlot = SaveManager.SaveSlot.A;
            public RecoveryInventory inventory = new RecoveryInventory();
            public PlayerVitals vitals = new PlayerVitals();
        }
        private sealed class RecoveryInventory { public byte character; }
        private sealed class PlayerRunStats { public Guid participantId; public int slot; public bool departed, retired; }
        private sealed class CoopLife { public Guid identity; public int deaths, revivedDeaths, reviveFloor; public bool downed; public byte phase; }
        private sealed class HostCheckpoint
        {
            public Guid id = Guid.NewGuid(), host;
            public bool ended;
            public uint epoch = 10, layout = 1;
            public int hostSeed = 42;
            public FloorDescriptor floor = new FloorDescriptor { generation = 3, epoch = 10 };
            public ulong incomeCommit;
            public long incomeCumulative;
            public readonly Dictionary<int, CheckpointPlayer> players = new Dictionary<int, CheckpointPlayer>();
            public readonly Dictionary<int, PlayerRunStats> stats = new Dictionary<int, PlayerRunStats>();
            public readonly Dictionary<int, CoopLife> lives = new Dictionary<int, CoopLife>();
        }
        private sealed class Peer
        {
            public Guid participantId;
            public int assignedSlot;
            public float lastRx;
            public byte charIdentity;
            public bool hasIdentity, recoveryRequired, hostResumeRequired;
        }
        private sealed class SteamTransportStub
        {
            public Func<string, bool> Authorize;
        }

        private const int MaxPeers = 3, VitalsRecordSize = 8;
        private const float PeerTimeout = 12f;
        private const byte LifePhaseAlive = 0, LifePhaseDowned = 1;

        private bool recoveryRuntimeEnabled = true, listenFailed, hosting, sessionStarted;
        private bool hostContinuationPending, hostContinuationPrepared, hostSelectingCharacter;
        private bool pendingStartSeen;
        private bool steamLobby, steamHostSide = true;
        private bool hybridOk = true, listenerOk = true;
        private string listenerError = "port-busy";
        private SteamBackendKind backendKind = SteamBackendKind.Sockets;
        private SteamTransportStub steamTransport;
        private int hybridCalls, listenerCalls, controlPeerChecks;
        private HostCheckpoint availableHostCheckpoint, pendingHostCheckpoint, continuingHostCheckpoint, diskCheckpoint;
        private string hostCheckpointPath = "host.bin", hostCheckpointError = "", linkError = "";
        private Guid participantId = Guid.NewGuid(), runBranchId;
        private uint sessionEpoch, statsRevision, vitalsRevision, coopLifeRevision;
        private int hostSeed, hostFloorCounter, myFloor;
        private float startLoadTimer, followLoadTimer;
        private LinkState link = LinkState.Idle;
        private readonly Dictionary<Guid, PlayerRunStats> participantHistory = new Dictionary<Guid, PlayerRunStats>();
        private readonly Dictionary<int, PlayerRunStats> runStats = new Dictionary<int, PlayerRunStats>();
        private readonly Dictionary<int, CoopLife> coopLives = new Dictionary<int, CoopLife>();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();

        private bool SteamHasLobby { get { return steamLobby; } }
        private bool SteamIsHostSide() { return steamHostSide; }
        private SteamBackendKind SelectedSteamBackendKind() { return backendKind; }
        private bool UseHybridHostTransport() { hybridCalls++; return hybridOk; }
        private bool BeginSteamHostListener(out string error)
        {
            listenerCalls++;
            error = listenerOk ? "" : listenerError;
            return listenerOk;
        }
        private bool IsSteamControlPeer(string id) { controlPeerChecks++; return id == "peer-ok"; }
        private static void RequireRecovery(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        private static string MenuText(string en, string zh) { return en; }
        private static byte[] ReadRecoveryFile(string path, byte kind) { return new byte[1]; }
        private static void WriteRecoveryFile(string path, byte kind, byte[] bytes) { }
        private HostCheckpoint DecodeHostCheckpoint(byte[] bytes) { return diskCheckpoint; }
        private static byte[] EncodeHostCheckpoint(HostCheckpoint checkpoint) { return new byte[1]; }
        private void ValidateHostCheckpointAssets(HostCheckpoint checkpoint) { }
        private void RebaseNpcCheckpoint(HostCheckpoint checkpoint, uint epoch) { }
        private void ClearPeerState() { }
        private void ClearEnemies() { }
        private void ResetCombatSession() { }
        private void ResetFloorDescriptors() { }
        private void ReleaseClientCheckpoint() { }
        private void ResetClientHostContinuation() { }
        private void ClearManualPeer() { }
        private void EnsureHostDeathHooks() { }
        private void OnCultistSessionJoinedInFoyer() { }
        private void ResetHeartStorageSession() { }
        private void AdoptIncomeContinuation(Guid branch, ulong commit, long cumulative) { }
        private void RestoreHostNpcTrades(HostCheckpoint checkpoint) { }
        private static PlayerRunStats CloneRunStats(PlayerRunStats stats) { return new PlayerRunStats { participantId = stats.participantId, slot = stats.slot }; }
        private CoopLife GetCoopLife(int slot) { return new CoopLife(); }
        private static void WriteVitalsRecord(byte[] bytes, int offset, int slot, PlayerVitals vitals) { }
        private static PlayerVitals ReadVitalsRecord(byte[] bytes, int offset) { return new PlayerVitals(); }
        private void RecordPersonalSlotEquipmentText(int slot, string text) { }
        private void SetHostCheckpointError(string error) { hostCheckpointError = error; }
        private void LogBoth(string text) { }

'@ + $beginMethod + @'

        private static EtgMultiplayerPlugin MakePlugin()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            HostCheckpoint cp = new HostCheckpoint { host = p.participantId };
            cp.players[0] = new CheckpointPlayer { identity = p.participantId };
            cp.stats[0] = new PlayerRunStats { participantId = p.participantId, slot = 0 };
            cp.lives[0] = new CoopLife { identity = p.participantId };
            p.availableHostCheckpoint = p.diskCheckpoint = cp;
            return p;
        }

        private static void Assert(bool cond, string label)
        {
            if (!cond) throw new Exception("FAIL " + label);
            Console.WriteLine("PASS " + label);
        }

        public static int Main()
        {
            EtgMultiplayerPlugin lanBlocked = MakePlugin();
            lanBlocked.listenFailed = true;
            lanBlocked.steamLobby = false;
            Assert(!lanBlocked.BeginHostContinuation() && !lanBlocked.hosting && !lanBlocked.sessionStarted,
                "lan-listen-failed-still-blocks-without-steam-lobby");

            EtgMultiplayerPlugin socketsHost = MakePlugin();
            socketsHost.listenFailed = true;
            socketsHost.steamLobby = true;
            socketsHost.backendKind = SteamBackendKind.Sockets;
            Assert(socketsHost.BeginHostContinuation()
                && socketsHost.hybridCalls == 1 && socketsHost.listenerCalls == 1
                && socketsHost.hosting && socketsHost.sessionStarted && socketsHost.hostContinuationPending,
                "steam-sockets-continuation-bypasses-udp-listenFailed-and-opens-listener");

            EtgMultiplayerPlugin legacyHost = MakePlugin();
            legacyHost.steamLobby = true;
            legacyHost.backendKind = SteamBackendKind.Legacy;
            legacyHost.steamTransport = new SteamTransportStub();
            Assert(legacyHost.BeginHostContinuation()
                && legacyHost.listenerCalls == 1
                && legacyHost.steamTransport.Authorize != null
                && legacyHost.steamTransport.Authorize("peer-ok")
                && legacyHost.controlPeerChecks == 1,
                "steam-legacy-continuation-opens-listener-and-authorizes-control-peer");

            EtgMultiplayerPlugin listenFail = MakePlugin();
            listenFail.steamLobby = true;
            listenFail.listenerOk = false;
            listenFail.listenerError = "port-busy";
            Assert(!listenFail.BeginHostContinuation()
                && listenFail.hostCheckpointError.Contains("port-busy")
                && !listenFail.hosting && !listenFail.sessionStarted,
                "steam-listener-failure-aborts-cleanly-without-half-open-state");

            Console.WriteLine("BATCH1_P0_FIXES_PASS");
            return 0;
        }
    }
}
'@

    $csPath = Join-Path $scratch 'Batch1HostContinuationTest.cs'
    $exePath = Join-Path $scratch 'Batch1HostContinuationTest.exe'
    [IO.File]::WriteAllText($csPath, $harness, [Text.UTF8Encoding]::new($false))
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $compileOut = @(& $csc -nologo -noconfig -utf8output -codepage:65001 -langversion:5 `
        "-r:$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\System.dll" `
        "-out:$exePath" $csPath 2>&1)
    if ($LASTEXITCODE -ne 0) {
        $compileOut | Write-Output
        throw "Batch1HostContinuationTest compile failed ($LASTEXITCODE)"
    }
    $runOut = @(& $exePath 2>&1)
    $runOut | Write-Output
    if ($LASTEXITCODE -ne 0) { throw "Batch1HostContinuationTest execution failed ($LASTEXITCODE)" }
}
finally {
    if (Test-Path -LiteralPath $scratch) {
        Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue
    }
}
