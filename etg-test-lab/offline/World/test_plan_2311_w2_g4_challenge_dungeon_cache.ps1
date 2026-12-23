#requires -Version 7.0
function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
$file = Resolve-EtgmSrc ((Join-Path $PSScriptRoot '../../..')) 'EtgMultiplayerChallengeRooms.cs'
$source = [IO.File]::ReadAllText($file)

function Get-MethodText([string] $name) {
    $pattern = '(?ms)^        private void ' + [regex]::Escape($name) + '\([^\r\n]*\)\r?\n        \{.*?^        \}'
    $blocks = [regex]::Matches($source, $pattern)
    if ($blocks.Count -ne 1) { throw "Expected one $name method" }
    return $blocks[0].Value
}

$tick = Get-MethodText 'TickNetworkChallengeRooms'
$clear = Get-MethodText 'ClearNetworkChallengeRooms'
$active = Get-MethodText 'TickActiveNetworkChallengeRooms'
# Keep the actual host snapshot scheduler, omitting unrelated Unity room and client logic.
$branches = [regex]::Matches($active, '(?ms)^            if \(!IsClient\)\r?\n            \{.*?^            \}')
$broadcast = @($branches | Where-Object { $_.Value.Contains('BroadcastRoomChallengeSnapshot();') })
if ($broadcast.Count -ne 1) { throw 'Expected one host snapshot branch' }

$cache = [regex]::Match($source, '(?ms)^        private sealed class ChallengeRoomCacheState\r?\n.*?^        private readonly ChallengeRoomCacheState challengeRoomCache = new ChallengeRoomCacheState\(\);')
if (!$cache.Success) { throw 'Missing ChallengeRoomCacheState' }

$code = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using EtgMultiplayer;

public sealed class ChallengeCacheProbe2311
{
        private sealed class Dungeon
        {
            public bool Destroyed;
            public static bool operator ==(Dungeon a, Dungeon b)
            {
                bool aNull = object.ReferenceEquals(a, null) || a.Destroyed;
                bool bNull = object.ReferenceEquals(b, null) || b.Destroyed;
                if (aNull && bNull) return true;
                if (aNull || bNull) return false;
                return object.ReferenceEquals(a, b);
            }
            public static bool operator !=(Dungeon a, Dungeon b) { return !(a == b); }
            public override bool Equals(object obj) { return this == (obj as Dungeon); }
            public override int GetHashCode() { return base.GetHashCode(); }
        }
        private sealed class GameManager
        {
            public static GameManager Current;
            public static bool HasInstance { get { return Current != null; } }
            public static GameManager Instance
            {
                get
                {
                    if (!HasInstance) throw new Exception("Unexpected singleton creation");
                    return Current;
                }
            }
            public Dungeon Dungeon = new Dungeon();
            public bool IsLoadingLevel;
            public bool IsFoyer;
        }
        private enum ChallengeModeType { None, Challenge }
        private sealed class ChallengeRoomGroup { }
        private sealed class ChallengeParticipant { }
        private bool sessionStarted = true;
        private bool IsClient = false;
        private object localNpcGunslingTarget = null;
        private bool allowDummies = true;
        private sealed class RoomHandler { }
        private readonly ChallengeSnapshotClockCore challengeClock = new ChallengeSnapshotClockCore();
        private readonly ChallengeRoomEventSequenceCore challengeRoomEventSequence = new ChallengeRoomEventSequenceCore();
        // No scheduler call here: probe the actual idle clock without advancing it.
        private float challengeSnapshotTimer { get { return (float)typeof(ChallengeSnapshotClockCore).GetField("challengeSnapshotTimer", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(challengeClock); } }
__CACHE__
        // This probe runs unlocked sessions only; reject unexpected policy calls.
        private bool hasLockedFloorDifficulty = false;
        private sealed class Rules { public byte ChallengeMode = 0; }
        private readonly Rules activeFloorDifficultyRules = new Rules();
        private static class ChallengeManager { public static ChallengeModeType ChallengeModeType; }
        private static class DifficultyModesPolicy
        {
            public static bool ShouldAcceptChallengeSnapshot(byte persistent, byte mode) { throw new Exception("locked session"); }
        }
        private static uint Counter(object core, string name)
        {
            return (uint)core.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(core);
        }
        private readonly Dictionary<int, ChallengeRoomGroup> challengeRoomGroups = new Dictionary<int, ChallengeRoomGroup>();
        private readonly List<int> challengeOwnerProfiles = new List<int>();
        private readonly List<int> challengeBossRooms = new List<int>();
        private readonly List<int> challengeWaveSequences = new List<int>();
        private ChallengeModeType currentMode;
        private readonly List<ChallengeModeType> sent = new List<ChallengeModeType>();
        private int CaptureRecoveryChallengeMode() { return (int)currentMode; }
        private bool CanCreateEnemyDummies() { return allowDummies; }
        private void BroadcastRoomChallengeSnapshot() { sent.Add(currentMode); }
        private void ClearNetworkAdrenaline() { }
        private void StopRoomChallengeGroup(ChallengeRoomGroup group, bool notify) { }
        private void ClearAllCircleBurstChallenge() { }
        private void ClearChallengeFriendlyFire() { }

__TICK__

__CLEAR__

        private void TickActiveNetworkChallengeRooms(float dt, int mode)
        {
            GameManager manager = GameManager.Instance;
__BROADCAST__
        }

        private static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception(label);
        }

        private static ChallengeCacheProbe2311 Start()
        {
            GameManager.Current = new GameManager();
            ChallengeCacheProbe2311 p = new ChallengeCacheProbe2311();
            p.challengeRoomCache.challengeGeneration = 1u;
            p.currentMode = ChallengeModeType.Challenge;
            p.TickNetworkChallengeRooms(0.01f);
            Check(p.challengeRoomCache.challengeSnapshotDungeon == GameManager.Current.Dungeon && p.challengeRoomCache.challengeSnapshotWasActive,
                "Active challenge did not cache the current dungeon");
            Check(p.sent.Count == 1 && p.sent[0] == ChallengeModeType.Challenge, "Missing initial snapshot");
            p.currentMode = ChallengeModeType.None;
            return p;
        }

        private void CheckReleased(string label)
        {
            Check(Object.ReferenceEquals(challengeRoomCache.challengeSnapshotDungeon, null) && !challengeRoomCache.challengeSnapshotWasActive,
                label + ": retained dungeon or activity flag");
            Check(sent.Count == 1, label + ": unexpected broadcast");
        }

        public static void Run()
        {
            ChallengeCacheProbe2311 p = Start();
            p.sessionStarted = false;
            p.TickNetworkChallengeRooms(3f);
            p.CheckReleased("Session ended");
            p = Start();
            GameManager.Current = null;
            p.TickNetworkChallengeRooms(3f);
            p.CheckReleased("Manager gone");
            p = Start();
            GameManager.Current.IsLoadingLevel = true;
            p.TickNetworkChallengeRooms(3f);
            p.CheckReleased("Loading");
            p = Start();
            GameManager.Current.IsFoyer = true;
            p.TickNetworkChallengeRooms(3f);
            p.CheckReleased("Foyer");

            p = Start();
            p.challengeRoomCache.challengeSnapshotWasActive = false;
            p.challengeClock.TickSnapshot(0.25f, false);
            p.challengeClock.TickSnapshot(0.5f, false);
            Check(p.challengeSnapshotTimer == 1.5f, "seed idle clock");
            Dungeon next = new Dungeon();
            GameManager.Current.Dungeon = next;
            p.TickNetworkChallengeRooms(0.1f);
            Check(Object.ReferenceEquals(p.challengeRoomCache.challengeSnapshotDungeon, next) && !p.challengeRoomCache.challengeSnapshotWasActive
                && p.challengeSnapshotTimer == 0f && p.sent.Count == 1, "Idle floor change kept stale cache");
            p = Start();
            p.allowDummies = false;
            GameManager.Current.Dungeon = next;
            p.TickNetworkChallengeRooms(0.1f);
            Check(p.challengeRoomCache.challengeSnapshotDungeon == next && !p.challengeRoomCache.challengeSnapshotWasActive
                && p.challengeSnapshotTimer == 0f && p.sent.Count == 1, "Dummy guard skipped floor change");

            p = Start();
            p.sessionStarted = false;
            p.ClearNetworkChallengeRooms();
            p.CheckReleased("Clear after leaving");
            p = Start();
            GameManager.Current = null;
            p.ClearNetworkChallengeRooms();
            p.CheckReleased("Clear without manager");
            p = Start();
            GameManager.Current.Dungeon = next;
            p.ClearNetworkChallengeRooms();
            p.CheckReleased("Clear on new floor");

            p = Start();
            p.TickNetworkChallengeRooms(0.25f);
            Check(p.sent.Count == 2 && p.sent[1] == ChallengeModeType.None && p.challengeRoomCache.challengeSnapshotWasActive,
                "Same-floor terminal None missing");
            p.TickNetworkChallengeRooms(1f);
            Check(p.sent.Count == 2, "Terminal None repeated early");
            p.TickNetworkChallengeRooms(1f);
            Check(p.sent.Count == 3 && p.sent[2] == ChallengeModeType.None, "Terminal None did not repeat");
            for (int i = 0; i < 7; i++) p.challengeRoomEventSequence.NextStoneWave();
            for (int i = 0; i < 9; i++) p.challengeClock.NextOwnerEvent();
            Check(Counter(p.challengeRoomEventSequence, "challengeWorldEventSequence") == 7
                && Counter(p.challengeClock, "challengeOwnerSequence") == 9, "seed clear counters");
            p.challengeRoomCache.challengeProfileTimer = 1.25f;
            p.ClearNetworkChallengeRooms();
            Check(p.challengeRoomCache.challengeSnapshotDungeon == GameManager.Current.Dungeon && p.challengeRoomCache.challengeSnapshotWasActive,
                "Same-floor clear lost terminal state");
            Check(p.challengeSnapshotTimer == 0f && p.challengeRoomCache.challengeProfileTimer == 0f
                && Counter(p.challengeRoomEventSequence, "challengeWorldEventSequence") == 0
                && Counter(p.challengeClock, "challengeOwnerSequence") == 0, "Clear did not reset counters");
            p.TickNetworkChallengeRooms(0.01f);
            p.TickNetworkChallengeRooms(2f);
            Check(p.sent.Count == 5 && p.sent[3] == ChallengeModeType.None && p.sent[4] == ChallengeModeType.None,
                "Same-floor clear stopped terminal rebroadcast");

            // Unity destroyed (fake-null) Dungeon must release managed reference on tick and clear.
            p = Start();
            p.challengeRoomCache.challengeSnapshotWasActive = false;
            p.challengeRoomCache.challengeSnapshotDungeon.Destroyed = true;
            GameManager.Current.Dungeon = null;
            p.TickNetworkChallengeRooms(0.1f);
            p.CheckReleased("Destroyed dungeon on tick with null current");

            p = Start();
            p.challengeRoomCache.challengeSnapshotDungeon.Destroyed = true;
            GameManager.Current.Dungeon = null;
            p.ClearNetworkChallengeRooms();
            p.CheckReleased("Destroyed dungeon on clear with null current");

            // Same destroyed Dungeon still referenced by GameManager.Current.Dungeon must normalize to true null.
            p = Start();
            p.challengeRoomCache.challengeSnapshotWasActive = false;
            p.challengeRoomCache.challengeSnapshotDungeon.Destroyed = true;
            p.TickNetworkChallengeRooms(0.1f);
            p.CheckReleased("Same destroyed dungeon on tick must release managed ref");

            p = Start();
            p.challengeRoomCache.challengeSnapshotDungeon.Destroyed = true;
            p.ClearNetworkChallengeRooms();
            p.CheckReleased("Same destroyed dungeon on clear must release managed ref");
        }
}
'@
$code = $code.Replace('__CACHE__', $cache.Value).Replace('__TICK__', $tick).Replace('__CLEAR__', $clear).Replace('__BROADCAST__', $broadcast[0].Value)
foreach ($unit in 'ChallengeSnapshotClockCore','ChallengeRoomEventSequenceCore') {
    $core = [IO.File]::ReadAllText((Resolve-EtgmSrc ((Join-Path $PSScriptRoot '../../..')) "EtgMultiplayer$unit.cs"))
    $code += [Environment]::NewLine + $core.Substring($core.IndexOf('namespace EtgMultiplayer'))
}
$name = 'ChallengeCacheProbe2311_' + [Guid]::NewGuid().ToString('N')
$code = $code.Replace('ChallengeCacheProbe2311', $name)
$types = Add-Type -TypeDefinition $code -Language CSharp -CompilerOptions '/langversion:5' -PassThru
$probe = $types | Where-Object { $_.FullName -eq $name }
$probe::Run()
'PASS #2311 w2 g4 challenge dungeon cache and terminal None rebroadcast'
