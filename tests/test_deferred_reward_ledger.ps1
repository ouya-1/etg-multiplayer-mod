#requires -Version 7.0
param(
    [string]$OutputDirectory,
    [switch]$NegativeControls
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$run = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else {
    Join-Path $env:TEMP ('etgm-deferred-ledger-' + [guid]::NewGuid().ToString('N'))
}
$null = New-Item -ItemType Directory -Force -Path $run
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

$miniText = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerMinigameAuthority.cs'))
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($miniText)
$plugin = @($tree.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
})[0]
$wanted = @(
    'StartHostParallelPunchout', 'TickPendingParallelPunchoutLoot', 'LogParallelPunchoutDeferred',
    'DeliverParallelPunchoutEntry', 'SettleHostParallelPunchout', 'ParallelPunchoutLootRetrySeconds',
    'parallelPunchoutLootPositions', 'parallelPunchoutRewardLedger', 'parallelPunchoutLastWakeRoom',
    'parallelPunchoutDeliverDelegate', 'parallelPunchoutLogDelegate', 'parallelPunchoutLootPending',
    'TryResolveParallelPunchoutAnchor', 'ResolveParallelPunchoutDrop', 'SpawnParallelPunchoutLoot',
    'SpawnParallelPunchoutLootEntry', 'ClearParallelPunchoutRuntime'
)
$slices = foreach ($name in $wanted) {
    $nodes = @($plugin.Members | Where-Object {
        ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
    })
    if ($nodes.Count -ne 1) { throw "Expected unique member EtgMultiplayerMinigameAuthority.$name (found $($nodes.Count))" }
    $nodes[0].ToFullString()
}

$shim = @'
using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public static MetalGearRatRoomController RegisteredRatRoom;
        public static T FindObjectOfType<T>() where T : class { return RegisteredRatRoom as T; }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static implicit operator Vector3(Vector2 v) { return new Vector3(v.x, v.y, 0f); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(0f, 0f, 0f); } }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
        public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); }
    }
    public static class Mathf { public static int FloorToInt(float v) { return (int)Math.Floor(v); } }
    public static class Time { public static float unscaledTime = 10f; public static float timeScale = 1f; }
    public class Transform { public Vector3 position; }
    public class GameObject { public int pickupId; public void SetActive(bool v) { } }
    public class Component : Object { public readonly Transform transform = new Transform(); public readonly GameObject gameObject = new GameObject(); }
}
public struct IntVector2 { public int x, y; public IntVector2(int x, int y) { this.x = x; this.y = y; } }
public static class GlobalItemIds { public const int RatKey = 727; }
public static class Vector3Ext { public static RoomHandler GetAbsoluteRoom(this Vector3 pos) { return UnityEngine.Object.RegisteredRatRoom == null ? null : UnityEngine.Object.RegisteredRatRoom.room; } }
namespace Dungeonator
{
    public enum CellType { WALL, PIT, FLOOR }
    public class CellData { public CellType type; public bool isOccupied, containsTrap, isExitCell; public RoomHandler parentRoom; }
    public class RoomArea { public IntVector2 basePosition, dimensions; }
    public class RoomHandler { public RoomArea area = new RoomArea(); }
    public class DungeonData
    {
        public readonly List<RoomHandler> rooms = new List<RoomHandler>();
        private readonly CellData[,] cells = new CellData[64, 64];
        public void SetCell(int x, int y, CellType type, RoomHandler room) { cells[x, y] = new CellData { type = type, parentRoom = room }; }
        public bool CheckInBoundsAndValid(int x, int y) { return x >= 0 && x < 64 && y >= 0 && y < 64 && cells[x, y] != null; }
        public CellData this[int x, int y] { get { return cells[x, y]; } }
    }
    public class Dungeon { public DungeonData data = new DungeonData(); }
}
public class MetalGearRatRoomController : Component { public RoomHandler room; }
public class PunchoutController : Component { public Component CoopCultist; }
public class HealthHaver { public bool IsDead; }
public class PlayerController : Component { public RoomHandler CurrentRoom; public bool IsGhost; public HealthHaver healthHaver = new HealthHaver(); }
public class GameManager { public static GameManager Instance; public static bool HasInstance { get { return Instance != null; } } public bool IsPaused; public Dungeon Dungeon; public PlayerController PrimaryPlayer; public PlayerController BestActivePlayer; }
public class PickupObject { public int PickupObjectId; public GameObject gameObject = new GameObject(); }
public static class PickupObjectDatabase
{
    public static readonly List<int> Lookups = new List<int>();
    public static PickupObject GetById(int id) { Lookups.Add(id); PickupObject p = new PickupObject { PickupObjectId = id }; p.gameObject.pickupId = id; return p; }
}
public class SpawnRecord { public int pickupId; public Vector2 position; }
public static class LootEngine
{
    public static readonly List<SpawnRecord> Spawned = new List<SpawnRecord>();
    public static void SpawnItem(GameObject prefab, Vector2 pos, Vector2 dir, float force) { Spawned.Add(new SpawnRecord { pickupId = prefab.pickupId, position = pos }); }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = 255;
        public bool hosting = true, IsClient, sessionStarted = true, localDowned;
        public int hostFloorCounter = 1, mySlot;
        public readonly List<string> logs = new List<string>();
        private readonly ParallelPunchoutState parallelPunchoutState = new ParallelPunchoutState();
        private byte parallelPunchoutSessionCounter, parallelPunchoutActiveSessionId, parallelPunchoutSettledSessionId;
        private uint minigameSequence;
        private bool parallelPunchoutHasLastTerminal, parallelPunchoutPostFightSpawned, parallelPunchoutClientFinished, parallelPunchoutPitfallHeld, parallelPunchoutSpawningOutcome;
        private ParallelPunchoutTerminal parallelPunchoutLastTerminal;
        private ParallelPunchoutReport parallelPunchoutClientFinalReport;
        private ParallelPunchoutStatus parallelPunchoutLastStatus;
        private PunchoutController parallelPunchoutLocal;
        private MinigameOutcome parallelPunchoutPendingOutcome;
        private byte parallelPunchoutStartFlags;
        private float parallelPunchoutStartResendTimer, parallelPunchoutSyncTimer;
        private readonly float[] parallelPunchoutTerminalRetryAt = new float[4];

        private void LogBoth(string msg) { logs.Add(msg); }
        private byte[] ConnectedMinigameSlots() { return new byte[] { 0 }; }
        private void ClearMinigameResult() { }
        private void ClearParallelPunchoutLocalInstance() { parallelPunchoutLocal = null; }
        private void SetParallelPunchoutPitfallHeld(bool held) { parallelPunchoutPitfallHeld = held; }
        private void HideParallelWaitingHud() { }
        private void ApplyParallelPunchoutTeamOutcome(ParallelPunchoutTerminal t) { }
        private void BroadcastWorldPacket(byte[] packet) { }
        private void ShowParallelMinigameResult(ParallelPunchoutTerminal t) { }
        private void SampleLocalParallelProgress(byte slot, bool finished, bool skipped, MinigameOutcome outcome) { }
        private void BroadcastParallelPunchoutStatus() { }
        private static int[] CopyPunchoutRewards(int[] rewards, int max, bool wire)
        {
            if (rewards == null) return new int[0];
            int n = Math.Min(rewards.Length, max);
            int[] copy = new int[n];
            Array.Copy(rewards, copy, n);
            return copy;
        }

        public int FixturePunchoutPendingCount { get { return parallelPunchoutRewardLedger.PendingCount; } }
        public bool FixturePunchoutStateSettled { get { return parallelPunchoutState.IsSettled; } }
        public void FixtureTickPendingPunchoutLoot() { TickPendingParallelPunchoutLoot(); }
        public void FixtureBeginAndFinishParallelPunchout(byte sessionId, byte keys, int[] rewards)
        {
            parallelPunchoutSessionCounter = sessionId;
            parallelPunchoutState.Begin(sessionId, new byte[] { 0 }, 1);
            parallelPunchoutActiveSessionId = sessionId;
            parallelPunchoutState.ApplyReport(0, sessionId, true, false, MinigameOutcome.PunchoutWin, 3, 100, keys, rewards);
            SettleHostParallelPunchout();
        }
        public void FixtureStartNewParallelPunchout()
        {
            StartHostParallelPunchout(new PunchoutController());
        }
        public void FixtureFinishActiveParallelPunchout(byte keys, int[] rewards)
        {
            parallelPunchoutState.ApplyReport(0, parallelPunchoutActiveSessionId, true, false, MinigameOutcome.PunchoutWin, 3, 100, keys, rewards);
            SettleHostParallelPunchout();
        }
'@ + "`n" + ($slices -join "`n") + "`n    }`n}"

$variants = @(@{ name = 'candidate'; old = ''; replacement = ''; expected = '' })
if ($NegativeControls) {
    $variants += @(
        @{ name = 'b1-fallback-spawn'; old = "            if (!GroundDropPosition.TryResolve(targetRoom, fallbackPos, true, out resolved)`n                || data[Mathf.FloorToInt(resolved.x), Mathf.FloorToInt(resolved.y)].parentRoom != targetRoom)`n                return false;"; replacement = "            if (!GroundDropPosition.TryResolve(targetRoom, fallbackPos, true, out resolved))`n                resolved = fallbackPos;"; expected = 'FAIL B1_no_floor_spawns_nothing' },
        @{ name = 'b3-wipe-on-new-session'; old = 'ClearParallelPunchoutRuntime(false);'; replacement = 'ClearParallelPunchoutRuntime(true);'; expected = 'FAIL B3_new_session_retains_old_debt' },
        @{ name = 'b4-skip-floor-abandon'; old = "parallelPunchoutRewardLedger.AbandonOtherFloors(hostFloorCounter, `"floor-exit`", parallelPunchoutLogDelegate);"; replacement = "/* muted */" ; old2 = "parallelPunchoutRewardLedger.Tick(hostFloorCounter, now,"; replacement2 = "parallelPunchoutRewardLedger.Tick(1, now,"; expected = 'FAIL B4_floor_exit_abandons_no_carry' }
    )
}
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$framework = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$baseSources = @(
    'src\EtgMultiplayerProtocol.cs',
    'src\EtgMultiplayerReliableStream.cs',
    'src\EtgMultiplayerBossChildrenWire.cs',
    'src\EtgMultiplayerPacketSlice.cs',
    'src\EtgMultiplayerMinigameAuthorityWire.cs',
    'src\EtgMultiplayerMinigameAuthorityState.cs',
    'src\EtgMultiplayerParallelPunchoutState.cs',
    'src\EtgMultiplayerDeferredRewardLedger.cs',
    'src\EtgMultiplayerGroundDropPosition.cs'
) | ForEach-Object { Join-Path $project $_ }

foreach ($v in $variants) {
    $code = $shim.Replace("`r`n", "`n")
    if ($v.old) {
        $needle = $v.old.Replace("`r`n", "`n")
        if ([regex]::Matches($code, [regex]::Escape($needle)).Count -ne 1) { throw "Mutation anchor not unique: $($v.name)" }
        $code = $code.Replace($needle, $v.replacement)
    }
    if ($v.old2) {
        $needle2 = $v.old2.Replace("`r`n", "`n")
        if ([regex]::Matches($code, [regex]::Escape($needle2)).Count -ne 1) { throw "Mutation anchor2 not unique: $($v.name)" }
        $code = $code.Replace($needle2, $v.replacement2)
    }
    $shimPath = Join-Path $run ($v.name + '_Shim.cs')
    [IO.File]::WriteAllText($shimPath, $code)
    $exe = Join-Path $run ($v.name + '.exe')
    & $compiler -nologo -noconfig -codepage:65001 -langversion:5 -nowarn:0169,0414,0649,0162 "-out:$exe" `
        "-r:$framework\System.dll" "-r:$framework\System.Core.dll" $baseSources $shimPath (Join-Path $PSScriptRoot 'DeferredRewardLedgerTests.cs')
    if ($LASTEXITCODE -ne 0) { throw "Compile failed: $($v.name)" }
    $out = @(& $exe 2>&1)
    $ec = $LASTEXITCODE
    if ($v.name -eq 'candidate') {
        $out | ForEach-Object { Write-Output $_ }
        if ($ec -ne 0) { throw "Candidate failed" }
    } else {
        if ($ec -ne 1 -or !($out -like ('*' + $v.expected + '*'))) {
            throw "Negative control not caught: $($v.name) exit=$ec out=$($out -join '; ')"
        }
        Write-Output "NEGATIVE $($v.name) caught"
    }
}
Write-Output "DEFERRED-REWARD-LEDGER-ALL-PASSED"
