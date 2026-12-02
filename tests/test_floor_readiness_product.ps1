param(
    [string]$FloorSource = '',
    [string]$FrozenCommon = '',
    [string]$Out = '',
    [switch]$ExpectFailure,
    [switch]$RecoveryProbe,
    [switch]$DeadlineProbe
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $FloorSource) { $FloorSource = Join-Path $project 'src' }
$FloorSource = (Resolve-Path -LiteralPath $FloorSource).Path
$common = Join-Path $project 'src'
$nativeInput = Join-Path $project 'decompiled/GameManager.cs'
if ($FrozenCommon) {
    $common = (Resolve-Path -LiteralPath $FrozenCommon).Path
    $nativeInput = Join-Path $common 'GameManager.cs'
}
if (-not $Out) { $Out = Join-Path $project ('local/floor-readiness-regression-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')) }
$Out = [IO.Path]::GetFullPath($Out)
if (Test-Path -LiteralPath $Out) { throw "Refusing to overwrite evidence: $Out" }
$null = New-Item -ItemType Directory -Path $Out
$inputs = @(
    (Join-Path $FloorSource 'EtgMultiplayerFloors.cs'),
    (Join-Path $FloorSource 'EtgMultiplayerBossRushFloors.cs'),
    (Join-Path $FloorSource 'BossRushRoutes.cs'),
    (Join-Path $common 'EtgMultiplayerCompatCustomFloor.cs'),
    (Join-Path $FloorSource 'EtgMultiplayerFloorTransitionTrace.cs'),
    (Join-Path $common 'EtgMultiplayerLayoutBarrier.cs'),
    (Join-Path $common 'EtgMultiplayerGenerationAuthority.cs'),
    (Join-Path $common 'EtgMultiplayerReconnect.cs'),
    (Join-Path $common 'EtgMultiplayerReadinessPolicy.cs'),
    (Join-Path $common 'EtgMultiplayerProtocol.cs'),
    (Join-Path $common 'EtgMultiplayerLobbyRules.cs'),
    (Join-Path $common 'EtgMultiplayerMod.cs'),
    $nativeInput,
    (Join-Path $PSScriptRoot 'FloorReadinessProductRegression.cs'),
    (Join-Path $PSScriptRoot 'FloorLoadFixtureHooks.cs'), $PSCommandPath)
if ($DeadlineProbe) { $inputs += Join-Path $PSScriptRoot 'FloorDeadlineTests.cs' }
$manifest = foreach ($inputPath in $inputs) {
    $target = Join-Path $Out (Split-Path -Leaf $inputPath)
    Copy-Item -LiteralPath $inputPath -Destination $target
    [ordered]@{source=$inputPath;snapshot=$target;sha256=(Get-FileHash -LiteralPath $target).Hash}
}
$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'inputs.json') -Encoding utf8NoBOM
function Extract([string]$Text, [string]$Anchor) {
    $start = $Text.IndexOf($Anchor, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing actual-product anchor: $Anchor" }
    $body = $Text.IndexOf('{', $start)
    if ($body -lt 0) { throw "Missing body: $Anchor" }
    $depth = 1
    for ($i = $body + 1; $i -lt $Text.Length; $i++) {
        if ($Text[$i] -eq '{') { $depth++ }
        if ($Text[$i] -eq '}') { $depth--; if ($depth -eq 0) { return $Text.Substring($start, $i - $start + 1) } }
    }
    throw "Unclosed body: $Anchor"
}
$floors = [IO.File]::ReadAllText((Join-Path $Out 'EtgMultiplayerFloors.cs'))
$layout = [IO.File]::ReadAllText((Join-Path $Out 'EtgMultiplayerLayoutBarrier.cs'))
$gen = [IO.File]::ReadAllText((Join-Path $Out 'EtgMultiplayerGenerationAuthority.cs'))
$reconnect = [IO.File]::ReadAllText((Join-Path $Out 'EtgMultiplayerReconnect.cs'))
$native = [IO.File]::ReadAllText((Join-Path $Out 'GameManager.cs'))
$protocol = [IO.File]::ReadAllText((Join-Path $Out 'EtgMultiplayerProtocol.cs'))
$revision = [regex]::Match($protocol, 'public const byte Revision = (\d+);').Groups[1].Value
if (-not $revision) { throw 'Current protocol revision not found.' }
$declarations = $floors.Substring($floors.IndexOf('private const byte MsgFloorDescriptor'),
    $floors.IndexOf('private void InstallFloorHooks') - $floors.IndexOf('private const byte MsgFloorDescriptor'))
$parts = @($declarations)
$floorFinalizer = $floors.Contains('public static Exception NativeFloorLoadFinalizer(')
if ($floorFinalizer) { $parts += Extract $floors 'public static Exception NativeFloorLoadFinalizer(' }
$deferredAdmission = $floors.Contains('private void TickRecoveryFloor(')
if ($deferredAdmission) {
    foreach ($anchor in @('private void QueueRecoveryFloor(', 'private void TickRecoveryFloor(', 'private void ApplyRecoveryFloor(')) {
        $parts += Extract $floors $anchor
    }
}
if ($floors.Contains('internal static class FloorWindowState')) { $parts += Extract $floors 'internal static class FloorWindowState' }
foreach ($anchor in @(
    'public static bool ClientDelayedFloorGuard(', 'public static bool LoadCustomLevelHook(',
    'public static void LoadCustomLevelPostfix(', 'private FloorDescriptor DescribeNativeDestination(',
    'private void BeginHostFloor(', 'private static byte[] BuildFloorDescriptor(',
    'private void AcceptFloorDescriptor(', 'private static bool FloorAlreadyStandsHere(',
    'private static bool NativeFloorReady(', 'private void HoldLobbyLoadInput(',
    'private void ReleaseLobbyLoadInput(', 'private void TickLobbyLoadBarrier(',
    'private byte LobbySeatReservationMask(', 'private bool LobbySeatReadyBindingMatches(',
    'private byte LobbyAckSeatsStillBound(',
    'private void AcceptLobbyGameplayBegin(', 'private static string NativeFloorReadyBreakdown(',
    'private static string InputOverrideBreakdown(', 'private void TickExplicitFloor(',
    'private void HandleFloorReady(', 'private void ResetFloorDescriptors(')) {
    $parts += Extract $floors $anchor
}
# #237 描述符前移 + FLOOR-TIMING：这些方法被上面已抽取的 BeginHostFloor / AcceptFloorDescriptor /
# TickExplicitFloor / HandleFloorReady / ResetFloorDescriptors 调用，必须一起抽取，否则夹具编译不过。
foreach ($anchor in @('private bool HostEarlyFloorDescriptorAllowed(', 'private void TryEarlyFloorDescriptor(',
    'private int SendEarlyFloorDescriptor(', 'private static long FloorTimingWallMs(',
    'private static string FloorTimingDeltaMs(', 'private void BeginHostFloorTiming(',
    'private void LogHostFloorTiming(', 'private void BeginClientFloorTiming(',
    'private void LogClientFloorTimingLoadEnd(', 'private void LogClientFloorTimingReadySent(',
    'private void LogHostPeerFloorTiming(')) { $parts += Extract $floors $anchor }
# New private gates live in the same owned product file, not an algorithm copied to the fixture.
foreach ($anchor in @('private static bool NativeFloorDestinationMatches(',
    'private bool ExplicitFloorRecoveryReady(',
    'private bool ClientFloorEstablished(',
    'private void ReleaseNetworkRestartInput(', 'private void BeginClientFloorWait(',
    'private bool ClientFloorWaitMatches(', 'private bool ClientFloorWaitExpired(',
    'private bool ClientFloorWaitAllowsReady(', 'private void FailClientFloorWait(')) {
    if ($floors.Contains($anchor)) { $parts += Extract $floors $anchor }
}
foreach ($anchor in @('private uint LocalLayoutHash(', 'private void WriteLayoutHashToFloorReady(',
    'private void AcceptPeerLayoutHash(', 'private int JudgePeerLayout(',
    'private bool PeerLayoutAllowsBegin(', 'private void TickLayoutBarrier(',
    'private void ShowLayoutNotice(', 'private void ResetLayoutForHostFloor(')) {
    $parts += Extract $layout $anchor
}
$parts += Extract $reconnect 'private static bool NativePlayerInputReady('
foreach ($anchor in @('private bool IsPastSceneCutsceneScene(', 'private static bool PlayerHasOnlyInputOverride(')) {
    if ($reconnect.Contains($anchor)) { $parts += Extract $reconnect $anchor }
}
if ($RecoveryProbe) {
    $mod = [IO.File]::ReadAllText((Join-Path $Out 'EtgMultiplayerMod.cs'))
    $parts += Extract $mod 'private bool RecoveryBaselineReady('
}
foreach ($anchor in @('private static bool IsCompleteGenAuthorityPacket(', 'private void HandleGenAuthorityChunk(',
    'private static byte[] ComputeGenAuthSha256(', 'private bool ClientGenAuthorityReadyForFloor(',
    'private bool ClientGenAuthorityPendingForFloor(')) { $parts += Extract $gen $anchor }
if ($gen.Contains('private static bool IsCompleteGenAuthorityPacketRange(')) {
    $parts += Extract $gen 'private static bool IsCompleteGenAuthorityPacketRange('
}
$generated = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Dungeonator;
using UnityEngine;
using HarmonyLib;
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
'@ + "`nprivate const byte ProtocolRevision = $revision;`n" + ($parts -join "`n") + "`n} }"
[IO.File]::WriteAllText((Join-Path $Out 'FloorProductPaths.cs'), $generated, [Text.UTF8Encoding]::new($false))
# Only the authored native route algorithm is used; coroutine/assets/scene services are fixtures.
$nativeMethods = @('public void LoadCustomLevel(', 'public void LoadNextLevel(',
    'public GameLevelDefinition GetLevelDefinitionFromName(') | ForEach-Object { Extract $native $_ }
$nativeGenerated = "using System; using System.Collections.Generic; using UnityEngine; using UnityEngine.SceneManagement;`npublic partial class GameManager {`n" + ($nativeMethods -join "`n") + "`n}"
[IO.File]::WriteAllText((Join-Path $Out 'NativeRouteBoundary.cs'), $nativeGenerated, [Text.UTF8Encoding]::new($false))
$exe = Join-Path $Out 'FloorReadinessProductRegression.exe'
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$compileSources = @(
    (Join-Path $Out 'FloorProductPaths.cs'), (Join-Path $Out 'NativeRouteBoundary.cs'),
    (Join-Path $Out 'EtgMultiplayerBossRushFloors.cs'), (Join-Path $Out 'BossRushRoutes.cs'),
    (Join-Path $Out 'EtgMultiplayerCompatCustomFloor.cs'),
    (Join-Path $Out 'EtgMultiplayerFloorTransitionTrace.cs'), (Join-Path $Out 'EtgMultiplayerLobbyRules.cs'),
    (Join-Path $Out 'EtgMultiplayerReadinessPolicy.cs'),
    (Join-Path $Out 'FloorReadinessProductRegression.cs'), (Join-Path $Out 'FloorLoadFixtureHooks.cs'))
$defines = @('FLOOR_READINESS_FIXTURE_BOUNDARIES')
if ($deferredAdmission) { $defines += 'DEFERRED_FIXTURE_FLOOR_ADMISSION' }
if ($floorFinalizer) { $defines += 'NATIVE_FLOOR_FINALIZER' }
if ($RecoveryProbe) { $defines += 'RECOVERY_FLOOR_INTEGRATION' }
if ($DeadlineProbe) {
    $defines += 'FLOOR_DEADLINE_PROBE'
    $compileSources += Join-Path $Out 'FloorDeadlineTests.cs'
}
$compileArgs = @('/nologo','/utf8output','/langversion:5',"/out:$exe") + $compileSources
if ($defines.Count) { $compileArgs += '/define:' + ($defines -join ';') }
$compiler = [ordered]@{path=$csc;sha256=(Get-FileHash -LiteralPath $csc).Hash}
$compiledInputs = @($compileSources | ForEach-Object {
    [ordered]@{path=$_;sha256=(Get-FileHash -LiteralPath $_).Hash}
})
$compileLog = @(& $csc @compileArgs 2>&1)
$compileExit = $LASTEXITCODE
$compileLog | Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
if ($compileExit -ne 0) { throw "Compilation failed ($compileExit): $Out" }
foreach ($inputIdentity in (@($compiler) + $compiledInputs)) {
    if ((Get-FileHash -LiteralPath $inputIdentity.path).Hash -cne $inputIdentity.sha256) {
        throw "Compiler input changed during compilation: $($inputIdentity.path)"
    }
}
$testLog = @(& $exe 2>&1)
$testExit = $LASTEXITCODE
$testLog | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
$failures = @($testLog | Where-Object { $_ -like 'FAIL *' })
$pass = if ($ExpectFailure) { $testExit -eq 1 -and $failures.Count -gt 0 } else { $testExit -eq 0 }
[ordered]@{
    passed=$pass;expectedFailure=$ExpectFailure.IsPresent;compileExit=$compileExit;testExit=$testExit;
    protocol=[int]$revision;recoveryProbe=$RecoveryProbe.IsPresent;deadlineProbe=$DeadlineProbe.IsPresent;nativeUnityExecution=$false;harmonyExecution=$false;
    productMethods='actual extracted floor/route/layout/trace/gen-chunk/input-gate methods';
    fixtureBoundaries='native coroutine/assets/scene/player, transport, checkpoint restore and gen-payload application';
    executableSha256=(Get-FileHash -LiteralPath $exe).Hash;failures=$failures;output=$testLog;
    compiler=$compiler;compiledInputs=$compiledInputs;compileCommand=(@($csc)+$compileArgs);out=$Out
} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
Write-Output ($testLog -join "`n")
Write-Output ("FLOOR-READINESS evidence=$Out compileExit=$compileExit testExit=$testExit expectedFailure=$($ExpectFailure.IsPresent)")
if (-not $pass) { throw 'Floor readiness result did not match expectation.' }
