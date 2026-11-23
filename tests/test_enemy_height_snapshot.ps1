#requires -Version 7.0
<#
.SYNOPSIS
    #612 offline: ordinary-enemy body HeightOffGround in the 0x10 snapshot.
.DESCRIPTION
    Compiles the real direct 0x10 encoder, decoder loop, complete-packet case,
    pending adoption, live application and ApplyEnemyVisibility, with only the
    Unity surface stubbed. The fixture creates actors and checks packets; it does
    not implement the wire. Static/CLR evidence only: no Unity start, game,
    Steam, pixels or native layer-order proof.
#>
param([string]$OutputDirectory = '', [ValidateSet(0,1,36)][int]$WriterRecords = 0)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $project ('build/enemy-height-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')) }
$run = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$buildRoot = [IO.Path]::GetFullPath((Join-Path $project 'build')).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($run) -notin @($tempRoot, $buildRoot)) {
    throw 'Output must be a direct TEMP or project build child.'
}
if (Test-Path -LiteralPath $run) { throw "Output directory already exists: $run" }
$ancestorPath = Split-Path -Parent $run
while (-not (Test-Path -LiteralPath $ancestorPath)) { $ancestorPath = Split-Path -Parent $ancestorPath }
$ancestor = Get-Item -LiteralPath $ancestorPath
while ($null -ne $ancestor) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Output has a reparse ancestor.' }
    $ancestor = $ancestor.Parent
}
Write-Output "ENEMY-HEIGHT output=$run; retain logs/result, remove registered generated source and executable."
$null = New-Item -ItemType Directory -Path $run
$owner = (Get-Acl -LiteralPath $run).Owner
$generatedFiles = [Collections.Generic.List[string]]::new()
$result = [ordered]@{ passed = $false; status = 'blocked'; nativeUnityExecution = $false
    output = $run; compileExit = $null; testExit = $null; cleanup = 'not-started' }
$runnerExit = 1
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'

function Get-Block([string]$Text, [string]$Header) {
    $at = $Text.IndexOf($Header, [StringComparison]::Ordinal)
    if ($at -lt 0) { throw "Missing block header: $Header" }
    if ($Text.IndexOf($Header, $at + 1, [StringComparison]::Ordinal) -ge 0) { throw "Duplicate block header: $Header" }
    $open = $Text.IndexOf([char]123, $at)
    $depth = 0
    for ($i = $open; $i -lt $Text.Length; $i++) {
        if ($Text[$i] -eq [char]123) { $depth++ }
        elseif ($Text[$i] -eq [char]125) { $depth--; if ($depth -eq 0) { return $Text.Substring($at, $i - $at + 1) } }
    }
    throw "Unbalanced block: $Header"
}
function Get-Between([string]$Text, [string]$Start, [string]$End) {
    $at = $Text.IndexOf($Start, [StringComparison]::Ordinal)
    if ($at -lt 0) { throw "Missing start marker: $Start" }
    if ($Text.IndexOf($Start, $at + 1, [StringComparison]::Ordinal) -ge 0) { throw "Duplicate start marker: $Start" }
    $to = $Text.IndexOf($End, $at, [StringComparison]::Ordinal)
    if ($to -lt 0) { throw "Missing end marker: $End" }
    return $Text.Substring($at, $to - $at)
}
function Get-Line([string]$Text, [string]$Marker) {
    $at = $Text.IndexOf($Marker, [StringComparison]::Ordinal)
    if ($at -lt 0) { throw "Missing line marker: $Marker" }
    if ($Text.IndexOf($Marker, $at + 1, [StringComparison]::Ordinal) -ge 0) { throw "Duplicate line marker: $Marker" }
    $start = $Text.LastIndexOf([char]10, $at) + 1
    $end = $Text.IndexOf([char]10, $at)
    if ($end -lt 0) { $end = $Text.Length }
    return $Text.Substring($start, $end - $start)
}

try {
if (-not (Test-Path -LiteralPath $csc)) { throw "csc.exe not found: $csc" }
$mod = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerMod.cs'), [Text.UTF8Encoding]::new($false))
$world = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerWorld.cs'), [Text.UTF8Encoding]::new($false))
$protocol = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerProtocol.cs'), [Text.UTF8Encoding]::new($false))
$revision = [int]([regex]::Match($protocol, '(?m)^\s*public const byte Revision = (\d+);').Groups[1].Value)
$budget = [int]([regex]::Match($protocol, 'public const int DatagramBudget = (\d+);').Groups[1].Value)
$envelope = [int]([regex]::Match($protocol, 'public const int EnvelopeSize = (\d+);').Groups[1].Value)
$flags = Get-Between $mod 'private const byte EnemySnapFlagFlip = 1;' 'private const byte MsgEnemyRemove'
$constants = Get-Between $mod 'private const int EnemySnapshotRecordSize' 'private const int WindowId'
$encoder = Get-Block $mod 'private void BroadcastEnemySnapshotChunk(List<KeyValuePair<int, EnemyState>> alive, int start, int n)'
$handle = Get-Block $mod 'private void HandleEnemySnap(byte[] data)'
$decode = Get-Between $handle 'for (int off = 8; decoded < n' 'if (invalid > 0)'
$complete = Get-Between $mod 'case MsgEnemySnap:' 'case MsgEnemyRemove:'
$pending = Get-Block $world 'private sealed class PendingEnemyPose'
$visibility = Get-Block $mod 'private static void ApplyEnemyVisibility(EnemyState state)'
$sampleType = Get-Block $mod 'private sealed class EnemySample'
$sampleType = $sampleType.Replace('private sealed class EnemySample', 'public sealed class EnemySample')
$stateType = (Get-Block $mod 'private sealed class EnemyState').Replace('private sealed class EnemyState', 'public sealed class EnemyState')
$applySample = Get-Block $mod 'private bool ApplyEnemySnapSample('
$applyPending = Get-Block $mod 'private bool ApplyPendingEnemyPoseAfterSpawn('
$isNewer = Get-Block $mod 'private static bool IsEnemySampleNewer('
$spawnHeight = Get-Line $mod 'st.bodyHeight = st.actor.sprite != null ? st.actor.sprite.HeightOffGround : 0f;'

$source = @"
using System;
using System.Collections.Generic;
using GameObject = EtgMultiplayer.GameSurface;
namespace EtgMultiplayer
{
    public static class WireProtocol
    {
        public const uint Magic = 0x4D475445;
        public const byte Revision = $revision;
        public const int DatagramBudget = $budget;
        public const int EnvelopeSize = $envelope;
        public const int MaxInnerPayload = DatagramBudget - EnvelopeSize;
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }
    public static class Mathf
    {
        public static float Round(float value) { return (float)Math.Round(value); }
        public static float Clamp(float value, float min, float max) { return Math.Max(min, Math.Min(max, value)); }
    }
    public static class Time { public static float unscaledTime = 10f; }
    public sealed class RendererState { public bool enabled = true; }
    public sealed class GameSurface
    {
        public Transform transform = new Transform();
        public bool activeInHierarchy = true;
        public T GetComponent<T>() where T : class { return null; }
        public T GetComponentInChildren<T>() where T : class { return null; }
    }
    public sealed class Transform { public Vector3 position; }
    public sealed class AIBeamShooter { }
    public sealed class NetworkEnemyReplica { public bool engaged; }
    public sealed class PositionSampleHistory
    {
        public PositionSampleHistory(float interval) { }
        public void Add(float horizontal, float vertical, float received, uint sequence) { }
    }
    public sealed class RigidbodyState
    {
        public bool enabled = true;
        public bool CollideWithOthers = true;
    }
    public sealed class AnimationClip { }
    public sealed class SpriteLibrary { public AnimationClip[] clips; }
    public sealed class tk2dSpriteAnimator
    {
        public AnimationClip CurrentClip;
        public SpriteLibrary Library;
        public int CurrentFrame;
        public float ClipFps;
    }
    public class tk2dBaseSprite
    {
        public float HeightOffGround;
        public bool FlipX;
        public int spriteId;
        public bool enabled;
        public int depthUpdates;
        public RendererState renderer = new RendererState();
        public GameSurface gameObject = new GameSurface();
        public void UpdateZDepth() { depthUpdates++; }
    }
    public class AIActor
    {
        public float LocalTimeScale = 1f;
        public tk2dSpriteAnimator animator;
        public Transform transform = new Transform();
        public tk2dBaseSprite sprite = new tk2dBaseSprite();
        public GameSurface gameObject = new GameSurface();
        public RigidbodyState specRigidbody = new RigidbodyState();
        public GameSurface ShadowObject;
        public bool IsGone, HasBeenEngaged;
        public T GetComponent<T>() where T : class { return animator as T; }
        public T GetComponentInChildren<T>() where T : class { return null; }
    }
$sampleType
    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = WireProtocol.Magic;
        private const byte MsgEnemySnap = 0x10;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private long snapChunksSent;
        private const int MaxPendingEnemyPoses = 128;
        private const int MaxMissingEnemyIds = 64;
$flags
$constants
$stateType
$pending
        private long snapUndefinedFlagCount;
        private int snapRxCount, snapInvalidCount, enemyPoseRejects, enemyMissingClears,
            enemyStaleRejects, unseenSnapWarnings;
        private bool listenFailed;
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<int, PendingEnemyPose> pendingEnemyPoses = new Dictionary<int, PendingEnemyPose>();
        private readonly Dictionary<int, object> pendingEnemySpawns = new Dictionary<int, object>();
        private readonly HashSet<int> missingEnemyIds = new HashSet<int>();
        private readonly List<EnemySample> enemySamplePool = new List<EnemySample>();
        private readonly List<KeyValuePair<int, EnemyState>> snapshotActors =
            new List<KeyValuePair<int, EnemyState>>();
        private byte[] capturedPacket;
        private static bool SampleEnemyBeamHoldActive(EnemyState state) { return false; }
        private static EnemyGunPose SampleAuthorityWeaponRenderBits(AIActor actor, out bool gunDrawn, out bool handDrawn)
        {
            gunDrawn = true;
            handDrawn = true;
            return new EnemyGunPose();
        }
        private void BroadcastWorldPacket(byte[] packet) { capturedPacket = packet; }
        private float SampleArrivalTime() { return Time.unscaledTime; }
        private bool IsEnemyTombstoned(int id) { return false; }
        private void ProfileEntityRecords(int count) { }
        private void ProfileInvalidPacket(byte message) { }
        private void ProfileMergedSample() { }
        private void ProfileStaleSample(int count) { }
        private void LogBoth(string message) { }
        private void ApplyEnemyPresence(EnemyState state) { }
$encoder
$handle
$isNewer
$applySample
$applyPending
        public void AddSnapshotActor(int id, float height, float fps = 10f)
        {
            AIActor actor = new AIActor();
            AnimationClip clip = new AnimationClip();
            actor.animator = new tk2dSpriteAnimator { CurrentClip = clip, ClipFps = fps, Library = new SpriteLibrary { clips = new[] { clip } } };
            actor.sprite.HeightOffGround = height;
            actor.transform.position = new Vector3((float)(-id * 2), (float)(id * 3), 0f);
            EnemyState state = new EnemyState();
            state.sampleSeq = 0x12345678u;
            state.actor = actor;
            snapshotActors.Add(new KeyValuePair<int, EnemyState>(id, state));
        }
        public byte[] BroadcastAndCapture()
        {
            capturedPacket = null;
            BroadcastEnemySnapshotChunk(snapshotActors, 0, snapshotActors.Count);
            return capturedPacket;
        }
        public EnemySample[] DecodeSnapshot(byte[] data, out int decodedCount, out int invalid, out int undefinedFlags)
        {
            int n = data[6];
            invalid = 0;
            undefinedFlags = 0;
            enemySamplePool.Clear();
            int decoded = 0;
            long previousUndefined = snapUndefinedFlagCount;
$decode
            undefinedFlags = (int)(snapUndefinedFlagCount - previousUndefined);
            decodedCount = decoded;
            EnemySample[] result = new EnemySample[decoded];
            for (int i = 0; i < decoded; i++) result[i] = enemySamplePool[i];
            return result;
        }
        private EnemySample GetEnemySample(int index)
        {
            while (enemySamplePool.Count <= index) enemySamplePool.Add(new EnemySample());
            return enemySamplePool[index];
        }
        public int EnemySnapshotRecordSizeForTest { get { return EnemySnapshotRecordSize; } }
        public int EnemySnapshotChunkSizeForTest { get { return EnemySnapshotChunkSize; } }
        private static bool CompleteSnapshot(byte[] data)
        {
            switch (data[4])
            {
$complete
                default: return false;
            }
        }
        public bool CompleteSnapshotForTest(byte[] data) { return CompleteSnapshot(data); }
        public EnemyState SpawnWithoutPoseForTest()
        {
            EnemyState st = new EnemyState();
            st.actor = new AIActor();
            st.actor.sprite.HeightOffGround = 2.5f;
$spawnHeight
            return st;
        }
        public EnemyState QueuePendingForTest(byte[] packet)
        {
            HandleEnemySnap(packet);
            EnemyState state = new EnemyState { actor = new AIActor(), replica = new NetworkEnemyReplica() };
            enemyStates.Add(BitConverter.ToUInt16(packet, 8), state);
            return state;
        }
        public float PendingHeightForTest(int id) { return pendingEnemyPoses[id].height; }
        public EnemyState AdoptPendingForTest(int id)
        {
            EnemyState state = enemyStates[id];
            if (!ApplyPendingEnemyPoseAfterSpawn(id, state, state.actor.gameObject))
                throw new Exception("Pending sample was not applied");
            return state;
        }
        public EnemyState ApplyLiveForTest(EnemySample sample)
        {
            EnemyState state = new EnemyState { actor = new AIActor(), replica = new NetworkEnemyReplica() };
            if (!ApplyEnemySnapSample(state, sample, Time.unscaledTime))
                throw new Exception("Live sample was not applied");
            ApplyEnemyVisibility(state);
            return state;
        }
$visibility
        public void ApplyVisibilityForTest(EnemyState state) { ApplyEnemyVisibility(state); }
    }
}
"@
$generated = Join-Path $run 'EnemyHeightSnapshotTests.g.cs'
$generatedFiles.Add($generated)
[IO.File]::WriteAllText($generated, $source, [Text.UTF8Encoding]::new($false))
$fixture = Join-Path $PSScriptRoot 'EnemyHeightSnapshotTests.cs'
$exe = Join-Path $run 'EnemyHeightSnapshotTests.exe'
$generatedFiles.Add($exe)
$writer = Join-Path $project 'src/EtgMultiplayerEnemyGunPoseWire.cs'
$compile = @(& $csc -nologo -codepage:65001 -langversion:5 "-out:$exe" $generated $fixture $writer (Join-Path $project 'src/EtgMultiplayerProjectileWire.cs') 2>&1 | ForEach-Object { "$_" })
$result.compileExit = $LASTEXITCODE
$compile | Set-Content -LiteralPath (Join-Path $run 'compile.log') -Encoding utf8NoBOM
Write-Output $compile
if ($result.compileExit -ne 0) { throw 'COMPILE_FAILED(EnemyHeightSnapshot)' }
[string[]]$testArgs = @()
if ($WriterRecords) { $testArgs += "$WriterRecords" }
$output = @(& $exe @testArgs 2>&1 | ForEach-Object { "$_" })
$result.testExit = $LASTEXITCODE
$output | Set-Content -LiteralPath (Join-Path $run 'test.log') -Encoding utf8NoBOM
Write-Output $output
if ($result.testExit -ne 0) { throw 'TEST_FAILED(EnemyHeightSnapshot)' }
$result.passed = $true
$result.status = 'passed'
$runnerExit = 0
} catch {
    $result.error = $_.Exception.Message
    Write-Output "ENEMY-HEIGHT blocked: $($result.error)"
} finally {
    try {
        $ancestor = Get-Item -LiteralPath $run
        while ($null -ne $ancestor) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Output has a reparse ancestor.' }
            $ancestor = $ancestor.Parent
        }
        if ((Get-Acl -LiteralPath $run).Owner -ne $owner) { throw 'Output owner changed.' }
        $prefix = $run + '\'
        $consumers = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($prefix, [StringComparison]::OrdinalIgnoreCase) -ge 0)) })
        if ($consumers.Count -gt 0) { throw 'Output has active consumers.' }
        foreach ($path in $generatedFiles) {
            if (-not (Test-Path -LiteralPath $path)) { continue }
            $absolute = (Resolve-Path -LiteralPath $path).Path
            if ([IO.Path]::GetDirectoryName($absolute) -ne $run) { throw 'Generated path outside output.' }
            $item = Get-Item -LiteralPath $absolute
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Generated path is not a regular file.' }
            if ((Get-Acl -LiteralPath $absolute).Owner -ne $owner) { throw 'Generated owner changed.' }
            Remove-Item -LiteralPath $absolute -Confirm:$false
        }
        $result.cleanup = 'Removed registered generated source and executable; retained compile.log, test.log and result.json. Repository fixture remains an input.'
    } catch {
        $runnerExit = 1
        $result.passed = $false
        $result.status = 'blocked'
        $result.cleanup = "blocked: $($_.Exception.Message)"
    }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8NoBOM
}
Write-Output ('OUTPUT_DIRECTORY=' + $run)
exit $runnerExit
