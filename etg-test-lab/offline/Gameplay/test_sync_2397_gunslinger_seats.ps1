#requires -Version 7.0
param([switch]$Before)
# Compile the actual session, roster rebuild, reservation mask and difficulty code.
# Stand-ins are limited to unrelated Unity, checkpoint and transport lifecycle calls.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$null = Get-TestInputPlainItem $PSCommandPath
$index = New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$port = "$plugin.ParticipantIdentityPort"
$state = 'EtgMultiplayer.HostCheckpointCodecAndState'
$start = Get-TestMember -Index $index -Id "M:$plugin.StartSession(System.Boolean)"
if ($Before) {
    $headPath = [IO.Path]::GetRelativePath($root, $start.Path).Replace('\','/')
    $bridge = (git --no-optional-locks --no-lazy-fetch -c core.fsmonitor=false --no-pager -C $root show --no-textconv --no-ext-diff "HEAD:$headPath") -join [Environment]::NewLine
    if ($LASTEXITCODE) { throw "git show exited $LASTEXITCODE" }
    $head = New-TestInputIndex -VirtualSource @(@{ Path=$headPath; Text=$bridge })
    $start = Get-TestMember -Index $head -Id $start.Id
}
$code = @(
@'
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
namespace EtgMultiplayer {
'@
(New-TestProjection -Index $index -MemberIds @(
    'T:EtgMultiplayer.PeerHandle','T:EtgMultiplayer.SessionAuthorityCore','T:EtgMultiplayer.FloorArrivalHandoffCore',
    'T:EtgMultiplayer.DifficultyPresetId','T:EtgMultiplayer.RunDifficultyRules',
    'T:EtgMultiplayer.RunFloorDifficultySelection','T:EtgMultiplayer.RunFloorDifficultySelectionCore'
)).Code
(New-TestProjection -Index $index -Prefix 'static class FoyerLobbyRules {' -Suffix '}' -MemberIds 'M:EtgMultiplayer.FoyerLobbyRules.Count(System.Byte)').Code
(New-TestProjection -Index $index -Prefix 'static class WireProtocol {' -Suffix '}' -MemberIds 'F:EtgMultiplayer.WireProtocol.MaxPeers').Code
(New-TestProjection -Index $index -Prefix 'static class ParticipantIdentityFlow {' -Suffix '}' -MemberIds "M:EtgMultiplayer.ParticipantIdentityFlow.ResetParticipantRun($port)").Code
(New-TestProjection -Index $index -Prefix 'sealed class HostCheckpointCodecAndState {' -Suffix '}' -MemberIds @(
    "F:$state.runFloorDifficulty", "P:$state.RunFloorDifficulty", "M:$state.ResetRun",
    "M:$state.LockRun(System.Int32,EtgMultiplayer.RunDifficultyRules)",
    "M:$state.TrySelectFloor(System.UInt32,System.UInt32,EtgMultiplayer.RunDifficultyRules@)",
    "M:$state.FreezeFloor(System.UInt32,System.UInt32,System.Int32)"
)).Code
@'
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
        internal sealed class Peer {
            public Guid participantId;
            public int assignedSlot, loadedFloor, floorReplayedFloor, lastDropOperation;
            public bool recoveryRequired, hostResumeRequired;
            public object hostResumeSender;
        }
        private readonly Dictionary<int, object> hostCommittedRecoveryJournals = new Dictionary<int, object>();
        private bool IsClient { get { return false; } }
        private bool foyerRushFrozen, gunslingerRelayStarting;
        private int hostSeed;
        private byte lobbyMembers;
        private RunDifficultyRules lobbyDifficulty, gunslingerRelayRules;
        private sealed class Services {
            public void AdoptHostSeed(int seed) {}
            public void ScheduleHostStart(bool immediate) {}
            public void BindGameplayRun(EtgMultiplayerPlugin owner) {}
            public void Clear() {}
            public void EnterSession() {}
            public void ResetParticipantRun() {}
        }
        private readonly Services sessionFloorFollow = new Services(), runIdentityHello = new Services(),
            gameplayRunBranchIdentity = new Services(), lobbyReadiness = new Services(), checkpointHandoff = new Services();
        private void EndHostCheckpoint() {}
        private void ClearHostChestCarries() {}
        private uint NextSessionEpoch(uint previous, uint now) { return previous + 1; }
        private void EnsureWireSession() {}
        private void BeginRecoveryBarrier(string reason, ushort floor) {}
        private void TickRecoveryBarrier() {}
        private void ResetCombatSession() {}
        // Keep the two effects of ResetFloorDescriptors observed by this test.
        private void ResetFloorDescriptors() { ResetRunDifficultyState(); floorArrival.ReleaseLobbySeats(); }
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
$start.Source
(New-TestProjection -Index $index -Prefix 'internal struct ParticipantIdentityPort {' -Suffix '}' -MemberIds @(
    "F:$port.owner", "M:$port.#ctor($plugin)", "P:$port.IsClient", "P:$port.peers", "P:$port.participants", "M:$port.ResetCheckpoint"
)).Code
(New-TestProjection -Index $index -MemberIds @(
    "F:$plugin.MaxPeers", "F:$plugin.peers", "F:$plugin.participants", "F:$plugin.sessionAuthority", "P:$plugin.sessionEpoch",
    "F:$plugin.floorArrival", "P:$plugin.lobbyLoadMembers", "M:$plugin.ResetParticipantRun", "M:$plugin.LobbySeatReservationMask",
    "F:$plugin.checkpointCodecAndState", "P:$plugin.runFloorDifficulty", "P:$plugin.lockedRunDifficultyRules",
    "M:$plugin.CountAuthoritativeFloorParticipants", "M:$plugin.LockRunDifficultyOnSessionStart(System.Int32)",
    "M:$plugin.LockRunDifficultyOnSessionStart(System.Int32,EtgMultiplayer.RunDifficultyRules)",
    "M:$plugin.LockOrGetFloorDifficulty(System.UInt32,System.UInt32)", "M:$plugin.ResetRunDifficultyState"
)).Code
@'
        private static void Check(bool pass, string message) {
            if (!pass) throw new InvalidOperationException(message);
        }
        private static EtgMultiplayerPlugin AfterGuestTimeout(bool nativeRestart) {
            var p = new EtgMultiplayerPlugin();
            var live = new Peer { assignedSlot = 3, participantId = Guid.NewGuid(), loadedFloor = 5 };
            var timedOut = new Peer { assignedSlot = 1, participantId = Guid.NewGuid() };
            // Timeout has removed the first connection but reserved its old run identity.
            p.peers.Add(new PeerHandle { id = 3 }, live);
            p.participants.Add(live.participantId, live);
            p.participants.Add(timedOut.participantId, timedOut);
            p.lobbyMembers = 0x0B;
            p.gunslingerRelayStarting = nativeRestart;
            p.gunslingerRelayRules = RunDifficultyRules.CreateNormal();
            p.gunslingerRelayRules.ActiveFloorPlayerCount = 3;
            p.gunslingerRelayRules.ChallengeMode = 2;
            p.LockRunDifficultyOnSessionStart(3, p.gunslingerRelayRules);
            Check(p.LobbySeatReservationMask() == 0x0B, "pre-restart reserve must include three seats");
            return p;
        }
        private static void Verify(EtgMultiplayerPlugin p, byte mask, int count, float hp) {
            Check(p.LobbySeatReservationMask() == 0x09, "participant run did not rebuild from live peers");
            Peer live = p.peers[new PeerHandle { id = 3 }];
            Peer reserved;
            Check(p.participants.Count == 1 && p.participants.TryGetValue(live.participantId, out reserved) && reserved == live && live.loadedFloor == 0,
                "restart must retain only the connected identity and reset its floor");
            Check(p.runFloorDifficulty.HasPendingFloor && p.runFloorDifficulty.PendingEpoch == p.sessionEpoch
                && p.runFloorDifficulty.PendingGeneration == 1, "start must freeze the first floor before the next lookup");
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
$dir = Join-Path (Get-TestInputPlainItem ([IO.Path]::GetTempPath())).FullName ('.sync-2397-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $dir
try {
    $null = Get-TestInputPlainItem $dir
    $file = Join-Path $dir 'fixture.cs'
    $exe = Join-Path $dir 'fixture.exe'
    [IO.File]::WriteAllLines($file, [string[]]$code, [Text.UTF8Encoding]::new($false))
    $fw = Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319'
    & (Join-Path $fw 'csc.exe') /nologo /noconfig /utf8output /langversion:5 /codepage:65001 /nowarn:0649,0414 "/r:$fw\System.dll" "/out:$exe" $file
    $compileExit = $LASTEXITCODE
    Write-Output "Framework csc /langversion:5 exit=$compileExit"
    if ($compileExit) { throw "Compiler exit $compileExit" }
    & $exe
    $fixtureExit = $LASTEXITCODE
    Write-Output "Fixture exit=$fixtureExit"
    if ($fixtureExit) { throw "Fixture exit $fixtureExit" }
} finally {
    $null = Get-TestInputPlainItem $dir
    foreach ($artifact in @($file, $exe)) {
        if ($artifact -and (Test-Path -LiteralPath $artifact -PathType Leaf)) {
            Remove-Item -LiteralPath (Get-TestInputPlainItem $artifact).FullName
        }
    }
    [IO.Directory]::Delete($dir, $false)
}
