#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Current', 'Baseline')][string]$Control = 'Current',
    [string]$SourceDirectory = '',
    [string]$SourceRevision = '',
    [ValidateRange(1, 60)][int]$TimeoutSeconds = 60
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
if (-not $SourceDirectory) { $SourceDirectory = $project }
$sourceRoot = [IO.Path]::GetFullPath((Resolve-Path -LiteralPath $SourceDirectory).Path)
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'Out must be absolute.' }
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ine $tempRoot -or (Test-Path -LiteralPath $Out)) {
    throw 'Out must be a fresh direct child of TEMP.'
}
$ancestor = [IO.DirectoryInfo]::new($Out)
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Reparse output ancestor: $($ancestor.FullName)"
    }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $Out

function Product([string]$Name) {
    $path = Join-Path $sourceRoot ('src/' + $Name)
    if (-not (Test-Path -LiteralPath $path)) { throw "Missing product source: $path" }
    return [IO.File]::ReadAllText($path)
}
function Generated([string]$Name, [string]$Text) {
    $path = Join-Path $Out $Name
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    return $path
}

$result = [ordered]@{
    test = 'instant-slow'; status = 'INCOMPLETE'; control = $Control; sourceDirectory = $sourceRoot
    outputDirectory = $Out; compileExit = $null; testExit = $null; checks = $null; failures = $null
    errors = $null; failedNames = @(); nativeUnity = $false; boundary = 'Real product InstantSlowWire/InstantSlow members, native ApplySlowToEnemy postfix installation and Harmony patch. Unity object/coroutine scheduling, fake enemy table and peer map, and transport send are CLR models; no Unity object lifetime, resource, real network or pixel execution.'
}
$failed = $false
$exe = Join-Path $Out 'InstantSlowWireFixture.exe'
try {
    $fixturePath = Generated 'InstantSlowWireFixture.cs' ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'InstantSlowWireFixture.cs')))
    if ($SourceRevision) {
        $wireText = (& git -C $sourceRoot show ("${SourceRevision}:src/EtgMultiplayerInstantSlowWire.cs")) -join "`n"
        if ($LASTEXITCODE -ne 0) { throw "Missing baseline wire source: $SourceRevision" }
        $slowText = (& git -C $sourceRoot show ("${SourceRevision}:src/EtgMultiplayerInstantSlow.cs")) -join "`n"
        if ($LASTEXITCODE -ne 0) { throw "Missing baseline slow source: $SourceRevision" }
    } else {
        if ($Control -eq 'Baseline') {
            $wireText = @'
using System;
namespace EtgMultiplayer
{
    internal static class InstantSlowWire
    {
        internal const byte Message = 0x23;
        internal const int Size = 32;
        internal const int SourceSlotOffset = 5;
        internal const int SequenceOffset = 8;
        internal const int EnemyIdOffset = 12;
        internal const int FloorOffset = 14;
        internal const int InTimeOffset = 16;
        internal const int HoldTimeOffset = 20;
        internal const int OutTimeOffset = 24;
        internal const int ModifierOffset = 28;
        internal static byte[] Build(byte slot, uint sequence, int enemyId, int floor,
            float inTime, float holdTime, float outTime, float modifier, byte revision) { return null; }
        internal static bool Valid(byte[] packet, byte revision) { return false; }
        internal static bool Read(byte[] packet, out InstantSlowFrame frame) { frame = null; return false; }
    }
    internal sealed class InstantSlowFrame
    {
        internal byte Slot; internal uint Sequence; internal int EnemyId, Floor;
        internal float InTime, HoldTime, OutTime, Modifier;
    }
}
'@
            $slowText = @'
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class InstantSlowPending { internal byte[] packet; internal uint epoch; internal int floor; internal float nextSend, expires; }
        private readonly Dictionary<ulong, uint> instantSlowHighest = new Dictionary<ulong, uint>();
        private readonly Dictionary<uint, InstantSlowPending> pendingInstantSlow = new Dictionary<uint, InstantSlowPending>();
        private uint instantSlowSequence;
        private long instantSlowHostApplied, instantSlowClientApplied, instantSlowRelayed,
            instantSlowDuplicates, instantSlowInvalid, instantSlowRejectedClient;
        private void InstallInstantSlowHooks(Harmony harmony) { }
        public static void ApplySlowToEnemyPostfix(InstantlyDamageAllProjectile __instance, AIActor target) { }
        private void SubmitInstantSlow(AIActor target, float inTime, float holdTime, float outTime, float modifier) { }
        private void QueueInstantSlow(byte slot, int id, int floor, float inTime, float holdTime, float outTime, float modifier) { }
        private void TickInstantSlow() { }
        private uint NextInstantSlowSequence() { return ++instantSlowSequence; }
        private void BroadcastInstantSlow(byte slot, uint sequence, int enemyId, int floor,
            float inTime, float holdTime, float outTime, float modifier) { }
        private void HandleInstantSlow(byte[] packet, PeerHandle source) { }
        private bool ApplyInstantSlow(InstantSlowFrame frame, int expectedFloor) { return false; }
        private bool InstantSlowTargetValid(InstantSlowFrame frame, int expectedFloor) { return false; }
        private IEnumerator RadialSlowProgram(AIActor target, float inTime, float holdTime, float outTime, float modifier) { yield break; }
        private static bool SlowTargetAlive(AIActor target) { return false; }
        private void ClearInstantSlow() { }
    }
}
'@
        } else {
            $wireText = Product 'EtgMultiplayerInstantSlowWire.cs'
            $slowText = Product 'EtgMultiplayerInstantSlow.cs'
        }
    }
    $wire = Generated 'EtgMultiplayerInstantSlowWire.cs' $wireText
    $slow = Generated 'EtgMultiplayerInstantSlow.cs' $slowText
    $protocol = Generated 'InstantSlowProtocol.cs' (
        "namespace EtgMultiplayer { internal static class WireProtocol { public const uint Magic = 0x4D475445; public const byte Revision = 1;" +
        " public const int EnvelopeSize = 36; public const byte MsgWorldEnvelope = 0x0F;" +
        " public const int OffsetMagic = 0; public const int OffsetEnvelopeType = 4; public const int OffsetScope = 5;" +
        " public const int OffsetFloor = 6; public const int OffsetSessionEpoch = 8; public const int OffsetWireSessionId = 12;" +
        " public const int OffsetOriginBinding = 28; public const int OffsetInnerLength = 32; public const int OffsetReserved = 34;" +
        " public const ushort ReservedMustBeZero = 0; public const int DatagramBudget = 1200; public const int MaxInnerPayload = 1164;" +
        " public const byte ScopeFloor = 2; public const byte ScopeRun = 1; public const byte ScopeControl = 0;" +
        " public static bool IsKnownScope(byte scope) { return scope <= 2; }" +
        " public static bool IsPayloadLegalInScope(byte type, byte scope) { return true; } } }")
    $identitySource = Product 'EtgMultiplayerIdentity.cs'
    $revisionMatch = [regex]::Match($identitySource,
        '(?m)^        private const byte ProtocolRevision = WireProtocol\.Revision;')
    if (-not $revisionMatch.Success) { throw 'Product ProtocolRevision alias changed.' }
    $identity = Generated 'InstantSlowIdentity.cs' (
        "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { private const byte ProtocolRevision = WireProtocol.Revision; } }")
    $composition = Generated 'RadialSlowComposition.cs' (Product 'EtgMultiplayerRadialSlowComposition.cs')
    $protocolText = Product 'EtgMultiplayerProtocol.cs'
    $envelopeStart = $protocolText.IndexOf('    public struct WireEnvelope')
    $codecStart = $protocolText.IndexOf('    public static class EnvelopeCodec')
    if ($envelopeStart -lt 0 -or $codecStart -lt 0 -or $codecStart -lt $envelopeStart) {
        throw 'Product EnvelopeCodec/WireEnvelope layout changed.'
    }
    $envelopeEnd = $protocolText.IndexOf('    // The gate the product actually uses for an incoming remote pose', $codecStart)
    if ($envelopeEnd -lt 0) { throw 'Product EnvelopeCodec terminator changed.' }
    $codec = Generated 'InstantSlowEnvelope.cs' ("using System;`nnamespace EtgMultiplayer`n{`n" +
        $protocolText.Substring($envelopeStart, $envelopeEnd - $envelopeStart) + "}`n")
    $references = @('mscorlib.dll', 'System.dll', 'System.Core.dll') |
        ForEach-Object { Join-Path $env:WINDIR ('Microsoft.NET/Framework64/v4.0.30319/' + $_) }
    $core = Join-Path (Split-Path -Parent $project) 'BepInEx/core'
    $harmony = Join-Path $core '0Harmony.dll'
    if (-not (Test-Path -LiteralPath $harmony)) { throw "Missing Harmony assembly: $harmony" }
    foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        $source = Join-Path $core $name
        if (-not (Test-Path -LiteralPath $source)) { throw "Missing Harmony dependency: $source" }
        Copy-Item -LiteralPath $source -Destination (Join-Path $Out $name) -Force
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $arguments = @('-nologo', '-utf8output', '-langversion:5', "-out:$exe") +
        @($references | ForEach-Object { "-reference:$_" }) + @("-reference:$harmony", $fixturePath, $wire, $slow,
            $identity,
            $protocol, $codec, $composition)
    & $compiler @arguments *> (Join-Path $Out 'compile.log')
    $result.compileExit = $LASTEXITCODE
    if ($result.compileExit -ne 0) { throw 'Compilation failed.' }
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $exe; $start.WorkingDirectory = $Out; $start.UseShellExecute = $false
    $start.CreateNoWindow = $true; $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = [Text.Encoding]::UTF8; $start.StandardErrorEncoding = [Text.Encoding]::UTF8
    $process = [Diagnostics.Process]::new(); $process.StartInfo = $start
    $stdout = $stderr = $null
    if (-not $process.Start()) { throw 'Fixture did not start.' }
    $stdout = $process.StandardOutput.ReadToEndAsync(); $stderr = $process.StandardError.ReadToEndAsync()
    if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
        $process.Kill($true); $process.WaitForExit(); throw 'Fixture timed out.'
    }
    $result.testExit = $process.ExitCode
    [IO.File]::WriteAllText((Join-Path $Out 'test.log'), $stdout.GetAwaiter().GetResult())
    [IO.File]::WriteAllText((Join-Path $Out 'test.stderr.log'), $stderr.GetAwaiter().GetResult())
    $process.Dispose()
    $lines = [IO.File]::ReadAllLines((Join-Path $Out 'test.log'))
    if ($Control -eq 'Baseline') {
        $lines = [IO.File]::ReadAllLines((Join-Path $Out 'test.log'))
        $registration = @($lines | Where-Object { $_ -eq 'ERROR installation | EtgMultiplayer.EtgMultiplayerPlugin+FixtureAssertion: native ApplySlowToEnemy postfix was not installed' }).Count
        if ($result.testExit -ne 2 -or $registration -ne 1) {
            throw 'Baseline did not fail at the removed native hook.'
        }
        $result.checks = 0
        $result.status = 'EXPECTED_PRODUCT_REGRESSION'
    } else {
        $summary = @($lines | Where-Object { $_ -match '^INSTANT_SLOW ' })
        if ($summary.Count -ne 1 -or $summary[0] -notmatch '^INSTANT_SLOW checks=(\d+) failures=(\d+) errors=(\d+) nativeUnity=false$') {
            throw 'Missing complete fixture summary.'
        }
        $result.checks = [int]$Matches[1]; $result.failures = [int]$Matches[2]; $result.errors = [int]$Matches[3]
        $result.failedNames = @($lines | Where-Object { $_ -match '^(FAIL|ERROR) ' } | ForEach-Object { ($_ -split ' ', 3)[1] })
        if ($result.checks -le 0 -or $result.failures -ne @($lines | Where-Object { $_ -match '^FAIL ' }).Count -or
            $result.errors -ne @($lines | Where-Object { $_ -match '^ERROR ' }).Count) {
            throw 'Fixture summary does not match its case lines.'
        }
        if ($result.testExit -ne 0 -or $result.failures -ne 0 -or $result.errors -ne 0) {
            throw 'Current fixture failed.'
        }
        $result.status = 'PASS_OFFLINE_NOT_NATIVE'
    }
} catch {
    $failed = $true; $result.status = 'FAIL_EXECUTION_OR_VALIDATION'; $result.error = $_.Exception.Message
} finally {
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    $result | ConvertTo-Json -Depth 6
}
if ($failed) { throw 'Instant-slow fixture execution or validation failed.' }
