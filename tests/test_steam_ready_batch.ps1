#requires -Version 7.0
param([string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [ValidateSet('Current','Baseline','FanOutSingles','LoseCompletion','ReplayRejected')][string]$Control = 'Current')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
. (Join-Path $PSScriptRoot 'ReflectionWorldProjection.ps1')
function Source($file) {
    if ($Control -eq 'Baseline') {
        $lines = git -C (Split-Path -Parent $PSScriptRoot) show "9ff4208e:src/$file.cs"
        if ($LASTEXITCODE) { throw "Missing baseline source: $file" }
        return $lines -join "`n"
    }
    [IO.File]::ReadAllText((Join-Path $SourceDirectory "$file.cs"))
}
function Members($file,[string[]]$names,$owner='EtgMultiplayerPlugin') {
    $text = Source $file
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $class = @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $owner })
    foreach ($name in $names) {
        if ($name -eq 'InnerTypeOf' -and $owner -eq 'EtgMultiplayerPlugin') {
            Get-FixtureInnerTypeOverloads $root
            continue
        }
        $m = @($class.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if ($m.Count -ne 1) { throw "Missing/ambiguous $file $owner.$name" }
        $m[0]
    }
}
$methods = @(
    if ($Control -ne 'Baseline') {
        Members EtgMultiplayerMod @('RejectSendTo','CompleteSendTo','broadcastSends','SubmitReadySends')
        Members EtgMultiplayerPlayerMeshes 'meshChunkSends'
    }
    Members EtgMultiplayerMod @('BroadcastPacket','SendTo','TrySendTo','PeerSendable','TransportReady','TransportKind','InnerTypeOf','ChannelIdOf',
        'MaxPeers','MsgEnemySnap','MsgHeartbeat','SendHeartbeatTo','FillHeartbeatPacket','WritePacketHeader','PacketSize','Magic','RttStaleMs','GameplayHeartbeatInterval',
        'heartbeatFallbackPacket','HeartbeatDatagramCountSize','HeartbeatPingSize','HeartbeatPingTableSize','heartbeatPingTable','PingUnknown','PingTableFlag')
    Members EtgMultiplayerWorld @('BroadcastWorldPacket','WrapWorldPacket','WrapWithScope','SendWorldPacket','MsgWorldEnvelope','WorldEnvelopeSize')
    Members EtgMultiplayerPlayerMeshes @('ServiceLocalPlayerMesh','LocalPlayerMesh','PlayerMeshFrame','MeshWireSignature','BuildPlayerMeshPacket','WriteMeshShort',
        'MsgPlayerMesh','PlayerMeshHeaderSize','PlayerMeshVertexSize','PlayerMeshChunkVertices','MaxPlayerMeshVertices','MeshSendFramesPerTick','MaxQueuedMeshSendBytes','PendingMeshReassemblySeconds',
        'meshFramesStartedThisTick','meshQueuedSendBytes','meshChunksSent','meshQueuedFrames','meshFrameSendMsMax','meshFrameBytesMax','meshDirtyLatencyMsMax','playerMeshBytesSent')
    Members EtgMultiplayerPlayerMeshes 'genericBeamEncodeScratch'
    Members EtgMultiplayerSession 'PeerTimeout'
)
# Check the real snapshot producer edges without recreating actor/projectile serialization.
$enemy = Members EtgMultiplayerMod 'BroadcastEnemySnapshotChunk'
$shot = Members EtgMultiplayerProjectiles 'BroadcastProjectileChunk'
$shotSend = Members EtgMultiplayerProjectiles 'BroadcastProjectilePacket'
if ($shot.ToString() -notmatch 'BroadcastProjectilePacket\(packet\)') { throw 'Missing projectile broadcast wrapper' }
foreach ($m in $enemy,$shotSend) {
    $calls = @($m.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.Identifier.ValueText -ceq 'BroadcastWorldPacket' })
    if ($calls.Count -ne 1) { throw "Missing broadcast from $($m.Identifier)" }
}
$slices = 'using System; using System.Collections.Generic; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($methods -join "`n") + '}}'
if ($Control -eq 'FanOutSingles') {
    $slices = $slices.Replace('peers.Count > 1 ? activeTransport as IReadySendBatch : null','null')
    $expected = 'one bridge call for 2 ready recipients'
} elseif ($Control -eq 'LoseCompletion') {
    $slices = $slices.Replace('CompleteSendTo(item.Buffer, item.Peer, item.Policy, item.Result);','if (i == 0) CompleteSendTo(item.Buffer, item.Peer, item.Policy, item.Result);')
    $expected = 'mesh attempted/accepted accounting'
} elseif ($Control -eq 'ReplayRejected') {
    $slices = $slices.Replace('continueSkipped && item.Result == SendResult.NotAttempted','continueSkipped && item.Result != SendResult.Sent')
    $expected = 'mesh must finish this call, retrying only definite skips'
}
$trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
function Tree([string]$text) { $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)) }
Tree $slices
if ($Control -ne 'Baseline') { Tree (Source 'EtgMultiplayerEnemyTransmogrifyWire') }
foreach ($name in 'Transport','TransportPolicy','SteamSocketsTransport','SteamSocketsNative','Protocol','ReliableStream','WorkScheduler','ProjectileWire','GunSoulResetWire','PacketSlice') {
    Tree (Source "EtgMultiplayer$name")
}
$beamSyntax = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Source 'EtgMultiplayerCompatBeamRelay')).GetRoot()
$beamParts = foreach ($node in $beamSyntax.DescendantNodes()) {
    if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax] -and
        $node.Identifier.ValueText -in @('CompatBeamVertex','CompatBeamMeshHeader','CompatBeamMeshWire')) { $node.ToFullString() }
    if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $node.Identifier.ValueText -ceq 'CompatBeamMeshCodec') {
        'internal static class CompatBeamMeshCodec {'
        $node.Members | Where-Object { $_.Identifier.ValueText -cne 'TryDecodeHeader' } | ForEach-Object ToFullString
        '}'
    }
}
Tree ('using System; using System.Runtime.InteropServices; namespace EtgMultiplayer {' + ($beamParts -join "`n") + '}')
Tree ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'steam-sockets/FakeBridgeExports.cs')))
Tree ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'SendBoundaryTests.cs')).Replace('internal sealed class Peer','internal sealed partial class Peer'))
$prefix = if ($Control -eq 'Baseline') { "#define BEFORE_BATCH`n" } else { '' }
Tree ($prefix + [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'SteamReadyBatchTests.cs')))
$refs = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach ($path in ([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES') -split [IO.Path]::PathSeparator)) {
    $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path))
}
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$compiler = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('SteamReadySends', $trees.ToArray(), $refs.ToArray(), $options)
$stream = [IO.MemoryStream]::new()
try {
    $result = $compiler.Emit($stream)
    if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error) -join "`n") }
    $type = [Reflection.Assembly]::Load($stream.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin')
    try {
        $type::ReadyBatchChecks()
        if ($Control -notin 'Current','Baseline') { throw "Undetected mutation $Control" }
    } catch {
        if ($Control -in 'Current','Baseline' -or $_.Exception.GetBaseException().Message -cne $expected) { throw }
        "EXPECTED REGRESSION $Control : $expected"
    }
} finally { $stream.Dispose() }
'LIMITS: real managed world broadcast, heartbeat, policy, adapter and pinned DTO arrays; fake bridge and peers. Snapshot producer wiring is a source check only. No SDK, real transport latency, stutter attribution or WINDOW.'
