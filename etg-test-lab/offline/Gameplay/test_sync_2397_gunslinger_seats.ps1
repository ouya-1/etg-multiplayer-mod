#requires -Version 7.0
param([switch]$Before)
# Compile the actual session, roster rebuild, reservation mask and difficulty code.
# Stand-ins are limited to unrelated Unity, checkpoint and transport lifecycle calls.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
function Resolve-EtgmSrc([string]$fileName, [string]$revision) {
    if ($revision) {
        $tree = git --no-optional-locks -c core.fsmonitor=false --no-pager -C $root ls-tree -r --name-only $revision -- src
        if ($LASTEXITCODE) { throw "Cannot list src at $revision" }
        $hits = @($tree | Where-Object { [IO.Path]::GetFileName($_) -eq $fileName })
    } else {
        $hits = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Recurse -File -Force -Filter $fileName | ForEach-Object FullName)
    }
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0]
}
function Plain([string]$path) {
    $full = [IO.Path]::GetFullPath($path)
    for ($p = $full; ; $p = Split-Path -Parent $p) {
        if ($p -eq $root) {
            if ([IO.File]::GetAttributes($p) -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse: $p" }
            break
        }
        if (!$p.StartsWith($root + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Outside project: $path"
        }
        if ([IO.File]::GetAttributes($p) -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse: $p" }
    }
    if ((Resolve-Path -LiteralPath $full).Path -ne $full) { throw "Unexpected resolved path: $path" }
    $full
}
$null = Plain $PSCommandPath
function Source([string]$name) { [IO.File]::ReadAllText((Plain (Resolve-EtgmSrc "EtgMultiplayer$name.cs"))) }
function Member([string]$source, [string]$name, [int]$count = 1) {
    $pattern = '(?m)^(?<indent>[\t ]+)(?:public|private|internal) [^\r\n]*\b' + [regex]::Escape($name) +
        '\([^)]*\)\s*\{[\s\S]*?^\k<indent>\}'
    $found = [regex]::Matches($source, $pattern)
    if ($found.Count -ne $count) { throw "Expected $count declaration(s) of $name; got $($found.Count)" }
    foreach ($match in $found) { $match.Value }
}
$mod = Source 'Mod'
if ($Before) {
    $env:GIT_NO_LAZY_FETCH = '1'
    $headPath = Resolve-EtgmSrc 'EtgMultiplayerMod.cs' 'HEAD'
    $mod = (git --no-optional-locks -c core.fsmonitor=false --no-pager -C $root show --no-textconv --no-ext-diff "HEAD:$headPath") -join [Environment]::NewLine
    if ($LASTEXITCODE) { throw "git show exited $LASTEXITCODE" }
}
$difficulty = Source 'DifficultyRun'
$rules = Plain (Resolve-EtgmSrc 'EtgMultiplayerDifficultyRules.cs')
$code = @(
@'
using System;
using System.Collections.Generic;
namespace EtgMultiplayer {
    public static class FoyerLobbyRules {
'@
(Member (Source 'LobbyRules') 'Count')
@'
    }
    public static class Time { public static float unscaledTime = 25f; }
    public sealed class GameManager {
        public enum GameMode { NORMAL }
        public static GameManager Instance = new GameManager();
        public GameMode CurrentGameMode;
        public int CurrentRunSeed = 1, LastShortcutFloorLoaded, NextLevelIndex;
        public bool IsLoadingFirstShortcutFloor;
        public void SetNextLevelIndex(int level) { NextLevelIndex = level; }
        public void InitializeForRunWithSeed(int seed) {}
    }
    public sealed class EtgMultiplayerPlugin {
        private const int MaxPeers = 3;
        private sealed class Peer {
            public Guid participantId;
            public int assignedSlot, loadedFloor, floorReplayedFloor, lastDropOperation;
            public bool recoveryRequired, hostResumeRequired;
            public object hostResumeSender;
        }
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private readonly Dictionary<int, object> hostCommittedRecoveryJournals = new Dictionary<int, object>();
        private object continuingHostCheckpoint;
        private bool hostContinuationPending, hostContinuationPrepared;
        private bool IsClient { get { return false; } }
        private bool sessionStarted, lobbyReadyPending, foyerRushFrozen, gunslingerRelayStarting;
        private int hostSeed, hostFloorCounter, myFloor;
        private byte lobbyMembers, lobbyLoadMembers, lobbyStage, lobbyAcks, lobbyReady;
        private float lobbyLoadDeadline, lobbyLoadStartedAt, lobbySeconds, startLoadTimer;
        private Guid runId, runBranchId;
        private uint sessionEpoch;
        private RunDifficultyRules lobbyDifficulty, gunslingerRelayRules;
        private RunDifficultyRules lockedRunDifficultyRules, activeFloorDifficultyRules, pendingFloorDifficultyRules;
        private uint pendingFloorDiffEpoch, pendingFloorDiffGen, lockedFloorDiffEpoch, lockedFloorDiffGen;
        private bool hasPendingFloorDifficulty, hasLockedFloorDifficulty, legacyContinuationDifficultyMigrated;
        private void EndHostCheckpoint() {}
        private void ClearHostChestCarries() {}
        private uint NextSessionEpoch(uint previous, uint now) { return previous + 1; }
        private void EnsureWireSession() {}
        private Guid GameplayRunId() { return Guid.NewGuid(); }
        private void BeginRecoveryBarrier(string reason, ushort floor) {}
        private void TickRecoveryBarrier() {}
        private void ResetCombatSession() {}
        // Keep the two effects of ResetFloorDescriptors observed by this test.
        private void ResetFloorDescriptors() { ResetRunDifficultyState(); lobbyLoadMembers = 0; }
        private void ClearTimedOutFloorGate() {}
        private void ResetSharedKeysForNewRun() {}
        private void ResetBlankBossCapForNewRun() {}
        private void EnsureHostDeathHooks() {}
        private void ResetHeartStorageSession() {}
        private void ResetIncomeState() {}
        private void InstallLocalIncomeBaseline(ulong epoch, long sequence) {}
        private void LogBoth(string message) {}
        private int DerivedSeed(int seed, int floor) { return seed + floor; }
'@
(Member $mod 'StartSession')
(Member (Source 'Identity') 'ResetParticipantRun')
(Member (Source 'Floors') 'LobbySeatReservationMask')
(Member $difficulty 'CountAuthoritativeFloorParticipants')
(Member $difficulty 'LockRunDifficultyOnSessionStart' 2)
(Member $difficulty 'LockOrGetFloorDifficulty')
(Member $difficulty 'ClearPendingFloorDifficulty')
(Member $difficulty 'ResetRunDifficultyState')
@'
        private static void Check(bool pass, string message) {
            if (!pass) throw new InvalidOperationException(message);
        }
        private static EtgMultiplayerPlugin AfterGuestTimeout(bool nativeRestart) {
            var p = new EtgMultiplayerPlugin();
            var live = new Peer { assignedSlot = 3, participantId = Guid.NewGuid(), loadedFloor = 5 };
            var timedOut = new Peer { assignedSlot = 1, participantId = Guid.NewGuid() };
            // Timeout has removed the first connection but reserved its old run identity.
            p.peers.Add(3, live);
            p.participants.Add(live.participantId, live);
            p.participants.Add(timedOut.participantId, timedOut);
            p.lobbyMembers = 0x0B;
            p.gunslingerRelayStarting = nativeRestart;
            p.gunslingerRelayRules = RunDifficultyRules.CreateNormal();
            p.gunslingerRelayRules.ActiveFloorPlayerCount = 3;
            p.gunslingerRelayRules.ChallengeMode = 2;
            p.lockedRunDifficultyRules = p.gunslingerRelayRules;
            Check(p.LobbySeatReservationMask() == 0x0B, "pre-restart reserve must include three seats");
            return p;
        }
        private static void Verify(EtgMultiplayerPlugin p, byte mask, int count, float hp) {
            Check(p.LobbySeatReservationMask() == 0x09, "participant run did not rebuild from live peers");
            var rules = p.LockOrGetFloorDifficulty(p.sessionEpoch, 1u);
            float actual = rules.ComputeEffectiveMobHpMultiplier(rules.ActiveFloorPlayerCount);
            Check(p.lobbyLoadMembers == mask && rules.ActiveFloorPlayerCount == count
                && Math.Abs(actual - hp) < 0.0001f && rules.ChallengeMode == 2,
                string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "load mask={0:X2}, seats={1}, mob HP x{2:0.00}; expected {3:X2}/{4}/x{5:0.00}",
                    p.lobbyLoadMembers, rules.ActiveFloorPlayerCount, actual, mask, count, hp));
        }
        public static int Main() {
            try {
                var p = AfterGuestTimeout(true);
                p.StartSession(true);
                Verify(p, 0x09, 2, 1.15f);
                p.StartSession(true);
                Verify(p, 0x09, 2, 1.15f);
                var ordinary = AfterGuestTimeout(false);
                ordinary.StartSession(false);
                Verify(ordinary, 0x0B, 3, 1.35f);
                Console.WriteLine("PASS #2397: native restart 3 to 2, x1.15, repeat, normal snapshot unchanged");
                return 0;
            } catch (InvalidOperationException e) {
                Console.Error.WriteLine("FAIL #2397: " + e.Message);
                return 1;
            }
        }
    }
}
'@
)
$dir = Join-Path (Plain ([IO.Path]::GetTempPath())) ('.sync-2397-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $dir
try {
    $null = Plain $dir
    $file = Join-Path $dir 'fixture.cs'
    $exe = Join-Path $dir 'fixture.exe'
    [IO.File]::WriteAllLines($file, [string[]]$code, [Text.UTF8Encoding]::new($false))
    $fw = Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319'
    & (Join-Path $fw 'csc.exe') /nologo /noconfig /utf8output /langversion:5 /codepage:65001 /nowarn:0649,0414 "/r:$fw\System.dll" "/out:$exe" $file $rules
    $compileExit = $LASTEXITCODE
    Write-Output "Framework csc /langversion:5 exit=$compileExit"
    if ($compileExit) { throw "Compiler exit $compileExit" }
    & $exe
    $fixtureExit = $LASTEXITCODE
    Write-Output "Fixture exit=$fixtureExit"
    if ($fixtureExit) { throw "Fixture exit $fixtureExit" }
} finally {
    $null = Plain $dir
    foreach ($artifact in @($file, $exe)) {
        if ($artifact -and (Test-Path -LiteralPath $artifact -PathType Leaf)) {
            Remove-Item -LiteralPath (Plain $artifact)
        }
    }
    [IO.Directory]::Delete($dir, $false)
}
