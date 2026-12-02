#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Current', 'Baseline')][string]$Control = 'Current',
    [string]$SourceDirectory = '',
    [string]$SourceRevision = '',
    [string[]]$ExpectedFailures = @(),
    [ValidateSet('None', 'ConnectionSlot', 'ParameterAck', 'SlotWatermark', 'HostBindingRelay', 'DropBackpressure', 'DropIdentityDelay', 'ReplayRetired')][string]$Mutation = 'None',
    [string]$CoreDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/BepInEx/core',
    [string]$ParserDirectory = $PSHOME,
    [ValidateRange(1, 60)][int]$TimeoutSeconds = 60
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ReflectionWorldProjection.ps1')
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
$outputOwner = (Get-Acl -LiteralPath $Out).Owner
$scratch = Join-Path $Out 'scratch'
$null = New-Item -ItemType Directory -Path $scratch

function Product([string]$Name) {
    if ($SourceRevision) {
        $text = & git -C $sourceRoot show "${SourceRevision}:src/$Name"
        if ($LASTEXITCODE -ne 0) { throw "Missing baseline product: $Name" }
        return $text -join "`n"
    }
    $path = Join-Path $sourceRoot ('src/' + $Name)
    if (-not (Test-Path -LiteralPath $path)) { throw "Missing product source: $path" }
    return [IO.File]::ReadAllText($path)
}
function Syntax([string]$Text) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw 'Source syntax errors.' }
    return $tree.GetRoot()
}
function Member([string]$File, [string]$Name) {
    $root = Syntax (Product $File)
    $nodes = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Name
    })
    if ($nodes.Count -ne 1) { throw "Expected one product method: $File/$Name" }
    return $nodes[0]
}
function Generated([string]$Name, [string]$Text) {
    $path = Join-Path $scratch $Name
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    return $path
}

$result = [ordered]@{
    test = 'instant-slow'; status = 'INCOMPLETE'; control = $Control; sourceDirectory = $sourceRoot
    outputDirectory = $Out; compileExit = $null; testExit = $null; checks = $null; failures = $null
    errors = $null; failedNames = @(); nativeUnity = $false; sourceRevision = $SourceRevision; mutation = $Mutation
    cleanup = 'NOT_RUN'
    boundary = 'Actual InstantSlow/Wire, WireProtocol/EnvelopeCodec, HandleWorldEnvelope/IsCompleteWorldEnvelope, WrapWorldPacket/WrapWithScope, PlayerShotPeer, SendTo/TrySendTo, BroadcastPacket/BroadcastWorldPacket, transport policy and complete identity announcement implementation. Actual slow dispatcher/completeness branches and host connection/recovery gates extracted verbatim; unrelated branches omitted. ITransport returns scripted acceptance/WouldBlock, with three endpoint packet delivery. Unity objects/coroutines, roster setup, peer removal side effects and SDK are models. No Unity, physical network or pixel claim.'
}
$failed = $false
$process = $null
$exe = Join-Path $scratch 'InstantSlowWireFixture.exe'
try {
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $ParserDirectory $name)
    }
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
    if ($Mutation -ne 'None') {
        $before = $slowText
        if ($Mutation -eq 'ConnectionSlot') {
            $slowText = $slowText.Replace('Peer relaySource = PlayerShotPeer(frame.Slot);',
                'Peer relaySource = PlayerShotPeer(frame.Slot); if (frame.Slot != 0 && peers[source].assignedSlot != frame.Slot) return;')
        } elseif ($Mutation -eq 'SlotWatermark') {
            $slowText = $slowText.Replace('((ulong)binding << 32)', '((ulong)frame.Slot << 32)')
        } elseif ($Mutation -eq 'HostBindingRelay') {
            $slowText = $slowText.Replace('frame.OutTime, frame.Modifier, origin.originBinding);',
                'frame.OutTime, frame.Modifier);')
        } elseif ($Mutation -eq 'DropBackpressure') {
            $slowText = $slowText.Replace('instantSlowDeliveries.Add(new InstantSlowDelivery {', 'if (result == SendResult.Sent) instantSlowDeliveries.Add(new InstantSlowDelivery {')
        } elseif ($Mutation -eq 'DropIdentityDelay') {
            $slowText = $slowText.Replace('deferredInstantSlow.Add(new InstantSlowDeferred {', 'if (false) deferredInstantSlow.Add(new InstantSlowDeferred {')
        } elseif ($Mutation -eq 'ReplayRetired') {
            $slowText = $slowText.Replace('!RemoteIdentityAdmitted(deferred.frame.Slot, deferred.binding, origin)', 'origin == null || origin.originBinding != deferred.binding')
            $slowText = $slowText.Replace(' || InstantSlowBindingRetired(deferred.frame.Slot, deferred.binding)', '')
        } elseif ($Mutation -eq 'ParameterAck') {
            $root = Syntax $slowText
            $method = @($root.DescendantNodes() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
                    $_.Identifier.ValueText -ceq 'RetireInstantSlowRequest'
            })[0]
            $replacement = @'
private void RetireInstantSlowRequest(InstantSlowFrame frame) {
    foreach (uint sequence in new List<uint>(pendingInstantSlow.Keys)) {
        byte[] inner = new byte[InstantSlowWire.Size];
        Array.Copy(pendingInstantSlow[sequence].packet, WorldEnvelopeSize, inner, 0, inner.Length);
        if (BitConverter.ToUInt16(inner, 12) == frame.EnemyId
            && BitConverter.ToSingle(inner, 16) == frame.InTime && BitConverter.ToSingle(inner, 20) == frame.HoldTime
            && BitConverter.ToSingle(inner, 24) == frame.OutTime && BitConverter.ToSingle(inner, 28) == frame.Modifier)
            pendingInstantSlow.Remove(sequence);
    }
}
'@
            $slowText = $slowText.Remove($method.Span.Start, $method.Span.Length).Insert($method.Span.Start, $replacement)
        }
        if ($slowText -ceq $before) { throw "Mutation did not match: $Mutation" }
    }
    $wire = Generated 'EtgMultiplayerInstantSlowWire.cs' $wireText
    $slow = Generated 'EtgMultiplayerInstantSlow.cs' $slowText
    $root = Syntax (Product 'EtgMultiplayerProtocol.cs')
    $protocolTypes = @('WireProtocol', 'WireSessionKey', 'WireEnvelope', 'EnvelopeCodec')
    if ((Product 'EtgMultiplayerWorld.cs').Contains('ShotRecordLayout.')) { $protocolTypes += 'ShotRecordLayout' }
    $types = foreach ($name in $protocolTypes) {
        $nodes = @($root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -ne 1) { throw "Expected one protocol type: $name" }
        $nodes[0].ToString()
    }
    $protocol = Generated 'InstantSlowProtocol.cs' ('using System; using System.Text; namespace EtgMultiplayer {' + ($types -join "`n") + '}')
    $identitySource = Product 'EtgMultiplayerIdentity.cs'
    $revisionMatch = [regex]::Match($identitySource,
        '(?m)^        private const byte ProtocolRevision = WireProtocol\.Revision;')
    if (-not $revisionMatch.Success) { throw 'Product ProtocolRevision alias changed.' }
    $identity = Generated 'InstantSlowIdentity.cs' (
        "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { private const byte ProtocolRevision = WireProtocol.Revision; } }")
    $composition = Generated 'RadialSlowComposition.cs' (Product 'EtgMultiplayerRadialSlowComposition.cs')
    $announcements = Generated 'IdentityAnnouncements.cs' (Product 'EtgMultiplayerIdentityAnnouncements.cs')
    $policy = Generated 'TransportPolicy.cs' (Product 'EtgMultiplayerTransportPolicy.cs')
    $gunSoulWire = Generated 'GunSoulResetWire.cs' (Product 'EtgMultiplayerGunSoulResetWire.cs')
    $transportRoot = Syntax (Product 'EtgMultiplayerTransport.cs')
    $transportNames = @('TransportState','ChannelId','SendResult','ReceiveResult','DeliveryKind',
        'TransportSendPolicy','DisconnectReason','ReceivedPacket','ITransport')
    $hasReadyBatch = @($transportRoot.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InterfaceDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'IReadySendBatch' }).Count -gt 0
    if ($hasReadyBatch) { $transportNames += 'SteamSocketSend','IReadySendBatch','IPeerCongestionProbe' }
    $transportTypes = foreach ($name in $transportNames) {
        $nodes = @($transportRoot.DescendantNodes() | Where-Object {
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax]) -and $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -ne 1) { throw "Expected one transport type: $name" }
        $nodes[0].ToString()
    }
    $transport = Generated 'TransportTypes.cs' ('using System; using System.Net; namespace EtgMultiplayer {' + ($transportTypes -join "`n") + '}')
    $members = foreach ($name in @('HandleWorldEnvelope', 'IsCompleteWorldEnvelope', 'WrapWithScope', 'WrapWorldPacket', 'BroadcastWorldPacket')) {
        (Member 'EtgMultiplayerWorld.cs' $name).ToString()
    }
    $members += (Member 'EtgMultiplayerPlayerShotLease.cs' 'PlayerShotPeer').ToString()
    $sendMethods = @('SendTo','TrySendTo','ChannelIdOf','BroadcastPacket')
    if ($hasReadyBatch) {
        $sendMethods += 'RejectSendTo','CompleteSendTo','SubmitReadySends'
        $members += 'private long sendNotAttempted; private readonly SteamSocketSend[] broadcastSends = new SteamSocketSend[MaxPeers];'
    }
    foreach ($name in $sendMethods) {
        $members += (Member 'EtgMultiplayerMod.cs' $name).ToString()
    }
    $members += @(Get-FixtureInnerTypeOverloads (Syntax (Product 'EtgMultiplayerMod.cs')) | ForEach-Object { $_.ToString() })
    $complete = Member 'EtgMultiplayerMod.cs' 'IsCompletePacket'
    $completeSections = foreach ($label in @('InstantSlowWire.Message','MsgIdentity','MsgWorldEnvelope')) {
        $sections = @($complete.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchSectionSyntax] -and
                @($_.Labels | Where-Object { $_.ToString() -ceq "case ${label}:" }).Count -eq 1
        })
        if ($sections.Count -ne 1) { throw "Missing actual completeness branch: $label" }
        $sections[0].ToString()
    }
    $members += 'private static bool IsCompletePacket(byte[] data) {' + $complete.Body.Statements[0].ToString() +
        ' switch(data[4]) {' + ($completeSections -join "`n") + ' default: return false; } }'
    $worldPayload = Member 'EtgMultiplayerWorld.cs' 'IsWorldPayload'
    $slowPayload = @($worldPayload.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.BinaryExpressionSyntax] -and
            $_.ToString() -ceq 'type == InstantSlowWire.Message'
    })
    if ($slowPayload.Count -ne 1) { throw 'Missing actual slow world payload registration.' }
    $members += 'private static bool IsWorldPayload(byte type) { return ' + $slowPayload[0].ToString() + '; }'
    $client = Member 'EtgMultiplayerMod.cs' 'HandleWorldPacket'
    $branch = @($client.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
            $_.Condition.ToString() -ceq 'type == InstantSlowWire.Message'
    })
    if ($branch.Count -ne 1) { throw 'Missing real client dispatch branch.' }
    $members += 'private void HandleWorldPacket(byte[] data, PeerHandle from) { byte type = data[4]; if (' +
        $branch[0].Condition.ToString() + ') ' + $branch[0].Statement.ToString() + ' }'
    $hostEntry = Member 'EtgMultiplayerWorld.cs' 'HandleClientWorldPacket'
    $hostParts = @($hostEntry.Body.Statements | Select-Object -First 3 | ForEach-Object ToString)
    foreach ($condition in @('connection.recoveryRequired && packet[4] != MsgEnemyRequest',
            'packet[4] != MsgEnemyRequest && !recoveryReadiness.AllowGameplayRequest()',
            'packet[4] == InstantSlowWire.Message')) {
        $branch = @($hostEntry.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq $condition
        })
        if ($branch.Count -ne 1) { throw "Missing real host gate/dispatch: $condition" }
        $hostParts += 'if (' + $branch[0].Condition.ToString() + ') ' + $branch[0].Statement.ToString()
    }
    $members += 'private void HandleClientWorldPacket(byte[] packet, PeerHandle source) {' + ($hostParts -join "`n") + '}'
    $entry = Generated 'InstantSlowEntry.cs' ('using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($members -join "`n") + '} }')
    $references = @('mscorlib.dll', 'System.dll', 'System.Core.dll') |
        ForEach-Object { Join-Path $env:WINDIR ('Microsoft.NET/Framework64/v4.0.30319/' + $_) }
    $core = $CoreDirectory
    $harmony = Join-Path $core '0Harmony.dll'
    if (-not (Test-Path -LiteralPath $harmony)) { throw "Missing Harmony assembly: $harmony" }
    foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        $source = Join-Path $core $name
        if (-not (Test-Path -LiteralPath $source)) { throw "Missing Harmony dependency: $source" }
        Copy-Item -LiteralPath $source -Destination (Join-Path $scratch $name) -Force
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $poofWire = if ((Member 'EtgMultiplayerMod.cs' 'BroadcastPacket').ToString().Contains('EnemyTransmogrifyWire')) {
        @(Generated 'EnemyTransmogrifyWire.cs' (Product 'EtgMultiplayerEnemyTransmogrifyWire.cs'))
    } else { @() }
    $arguments = @('-nologo', '-utf8output', '-langversion:5', "-out:$exe") + $poofWire +
        @($references | ForEach-Object { "-reference:$_" }) + @("-reference:$harmony", $fixturePath, $wire, $slow,
            $identity,
            $protocol, $entry, $composition, $announcements, $policy, $transport, $gunSoulWire)
    & $compiler @arguments *> (Join-Path $Out 'compile.log')
    $result.compileExit = $LASTEXITCODE
    if ($result.compileExit -ne 0) { throw 'Compilation failed.' }
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $exe; $start.WorkingDirectory = $scratch; $start.UseShellExecute = $false
    if ($Control -eq 'Current' -and -not $SourceRevision -and $Mutation -eq 'None') { $start.ArgumentList.Add('--allocation') }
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
    $process = $null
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
        if ($ExpectedFailures.Count) {
            if ($result.testExit -ne 1 -or $result.errors -ne 0 -or
                (@($result.failedNames | Sort-Object) -join '|') -cne (@($ExpectedFailures | Sort-Object) -join '|')) {
                throw 'Negative control did not produce the exact expected behavioral failures.'
            }
            $result.status = 'EXPECTED_PRODUCT_REGRESSION'
        } else {
            if ($result.testExit -ne 0 -or $result.failures -ne 0 -or $result.errors -ne 0) {
                throw 'Current fixture failed.'
            }
            $result.status = 'PASS_OFFLINE_NOT_NATIVE'
        }
    }
} catch {
    $failed = $true; $result.status = 'FAIL_EXECUTION_OR_VALIDATION'; $result.error = $_.Exception.Message
} finally {
    try {
        if ($process -and -not $process.HasExited) { throw 'Owned child still active.' }
        $target = [IO.Path]::GetFullPath($scratch)
        if ([IO.Path]::GetDirectoryName($target) -ine $Out -or [IO.Path]::GetFileName($target) -cne 'scratch' -or
            [IO.Path]::GetDirectoryName($Out) -ine $tempRoot) { throw 'Cleanup outside owned output.' }
        $ancestor = [IO.DirectoryInfo]::new($target)
        while ($null -ne $ancestor) {
            if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw "Reparse output ancestor: $($ancestor.FullName)"
            }
            $ancestor = $ancestor.Parent
        }
        if ((Get-Acl -LiteralPath $Out).Owner -ne $outputOwner) { throw 'Output owner changed.' }
        foreach ($entry in Get-ChildItem -LiteralPath $target -Recurse -Force) {
            if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse descendant: $($entry.FullName)" }
        }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and $_.CommandLine -and $_.CommandLine.IndexOf($target,[StringComparison]::OrdinalIgnoreCase) -ge 0
        })
        if ($consumers.Count) { throw 'Live scratch consumer.' }
        Remove-Item -LiteralPath $target -Recurse -Force
        $result.cleanup = 'REMOVED_SCRATCH_LOGS_RETAINED'
    } catch { $result.cleanup = 'BLOCKED'; $result.cleanupError = $_.Exception.Message; $failed = $true }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    $result | ConvertTo-Json -Depth 6
}
if ($failed) { throw 'Instant-slow fixture execution or validation failed.' }
