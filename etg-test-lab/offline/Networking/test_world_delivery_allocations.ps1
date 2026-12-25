param([string]$Baseline)

$ErrorActionPreference = 'Stop'
if ($env:DOTNET_TieredCompilation -ne '0') {
    $previous = $env:DOTNET_TieredCompilation
    try {
        $env:DOTNET_TieredCompilation = '0'
        $arguments = if ($Baseline) { '-Baseline', $Baseline } else { @() }
        & (Join-Path $PSHOME 'pwsh') -NoProfile -NonInteractive -File $PSCommandPath @arguments
        if ($LASTEXITCODE) { throw "World delivery probe failed ($LASTEXITCODE)" }
    } finally { $env:DOTNET_TieredCompilation = $previous }
    return
}
$root = (Resolve-Path "$PSScriptRoot/../../..").Path
. "$root/tools/test_input_index.ps1"
$version = 'working-tree'
if ($Baseline) {
    $version = git --no-lazy-fetch -C $root rev-parse --verify --end-of-options "$Baseline^{commit}"
    if ($LASTEXITCODE) { throw 'Cannot resolve baseline' }
    $paths = git --no-lazy-fetch -C $root ls-tree -r --name-only $version -- src
} else {
    $paths = Get-EtgmSourceFile "$root/src" | ForEach-Object { [IO.Path]::GetRelativePath($root,$_.FullName).Replace('\','/') }
}
$whole = 'Transport TransportPolicy ProjectileWire StateCoalesce PacketSlice PacketInput GoopWire EnemyLaserWire EnemyHitBatchAckWire IngressState ModProtocolIngress WorldEnvelopeReceiver PacketEntry PoseBufferSlot CompatBeamRelay GoopReplayTimingRules' -split ' '
$parts = 'Protocol PacketValidation PacketCombat PacketWorld World IngressAdapter ModReceivePump PlayerMeshes PlayerShotLease EnemyLaserSights Goop GoopState GoopReplayApply GoopCaptureReplayCore' -split ' '
$inputs = foreach ($unit in $whole + $parts) {
    $path = @($paths -cmatch "/(EtgMultiplayer)?$unit\.cs$")
    if ($path.Count -ne 1) { throw "Ambiguous/missing $unit : $path" }
    if ($Baseline) {
        $text = (git --no-lazy-fetch -C $root show "${version}:$path") -join "`n"
        if ($LASTEXITCODE) { throw "Cannot read $path" }
    } else { $text = [IO.File]::ReadAllText((Join-Path $root $path[0])) }
    [pscustomobject]@{Path=$unit; Text=$text}
}
$index = New-TestInputIndex -VirtualSource $inputs
$units = @{}
foreach ($tree in $index.Compilation.SyntaxTrees) { $units[$tree.FilePath] = $tree.GetRoot().Members[0].Members }

function Pick($unit, $names, $owner = '') {
    $members = $units[$unit]
    if ($owner) { $members = ($members | Where-Object { $_.Identifier.ValueText -ceq $owner }).Members }
    $wanted = $names.Split(' ')
    $found = @()
    foreach ($member in $members) {
        $name = if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            $member.Declaration.Variables[0].Identifier.ValueText
        } else { $member.Identifier.ValueText }
        if ($name -cin $wanted) { $found += $name; $member.ToString() }
    }
    foreach ($name in $wanted) { if ($name -cnotin $found) { throw "Missing $unit/$name" } }
}

$projection = @(
    'using System; using System.Net; using System.Collections.Generic; using System.Text; using System.Runtime.InteropServices;'
    'namespace EtgMultiplayer {'
    'using Port = EtgMultiplayer.EtgMultiplayerPlugin; using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer; using Lease = EtgMultiplayer.EtgMultiplayerPlugin.PlayerShotOwnerLease;'
    Pick Protocol 'WireProtocol WireEnvelope WireSessionKey ShotRecordLayout EnvelopeCodec'
    'internal static class PacketValidationDispatcher {'
    Pick PacketValidation 'IsCompletePacketCore TryReadPacketOpcode TryValidatePacketRange TryValidatePacketShape' PacketValidationDispatcher
    'static bool TryValidatePacketCore(byte[] data,int offset,int length,byte opcode,PacketEntry entry,out bool valid) { bool whole = entry == PacketEntry.Whole; switch(opcode) {'
    foreach ($unit in 'PacketCombat','PacketWorld') {
        $validator = $units[$unit].Members | Where-Object { $_.Identifier.ValueText -ceq 'TryValidate' }
        foreach ($section in $validator.Body.Statements.Sections) {
            if ([string]$section.Labels[0].Value -cin 'Port.MsgPlayerMesh','Port.MsgPlayerMeshEnds','EnemyLaserWire.MsgEnemyLaser','GoopWire.MsgGoopOps') { $section.ToString() }
        }
    }
    'default: throw new NotSupportedException(); } } }'
    'internal sealed class GoopCaptureReplayCore {'
    Pick GoopCaptureReplayCore 'appliedGoopSequence hasAppliedGoopSequence goopSnapshotRequired goopInvalidDrops goopNextExpectedOpId appliedGoopOpPrefix goopCutApplied SnapshotRequired InvalidDrops NextExpectedOpId AppliedGoopOpPrefix AdmitLiveSequence ObserveReceived ObserveApplied FoldAppliedPrefix RequireSnapshot RejectInvalid' GoopCaptureReplayCore
    '} internal sealed class EtgMultiplayerGoopState {'
    Pick GoopState 'Capture goopNextExpectedOpId goopOpApplyFaults goopStaleDatagramDrops receivedGoopOps pendingGoopOps goopClock goopOpsReceived goopCellRecvAdd goopGapDetected' EtgMultiplayerGoopState
    '} public partial class EtgMultiplayerPlugin {'
    Pick World 'TryPrepareWorldEnvelope AdmitWorldEnvelope DispatchWorldEnvelope DeliverWorldInner CanBorrowEnvelopeInner BorrowEnvelopeInnerBuffer envelopeBorrowBuffers bossProgressReceive bossCharacterReceive bossAckReceive' EtgMultiplayerPlugin
    if (!$Baseline) { Pick World 'envelopeDispatchDepth' EtgMultiplayerPlugin }
    Pick IngressAdapter 'ingressRoutes coalescedUnpackScratch DispatchStateCoalescedBatch' EtgMultiplayerPlugin
    Pick PlayerMeshes 'HandleGenericBeamMesh RelayPlayerMeshPacket RentPacketBuffer ReturnPacketBuffer MaxPooledPacketBuffersPerSize meshPacketBufferPool IsCompletePlayerMesh IsCompletePlayerMeshSlice' EtgMultiplayerPlugin
    Pick Goop 'GoopJournalCapacity GoopUnresolvedCapacity GoopReceiveOpsPerFrame PendingGoopOp GoopTickClock' EtgMultiplayerPlugin
    Pick GoopReplayApply 'HandleGoopOps DrainReceivedGoopOps goopDrainCollect goopDrainArrived' EtgMultiplayerPlugin
    Pick EnemyLaserSights 'HostEnemyLaser EnemyLaserSightsState EnemyLaserTemplate hostEnemyLasers laserState CaptureEnemyLaser HandleEnemyLaser' EtgMultiplayerPlugin
    'private static class PlayerShotLeasePolicy {'
    Pick PlayerShotLease 'TryPlayerShotOwner PlayerShotOwnerContextCurrent PlayerShotOwnerCurrent' PlayerShotLeasePolicy
    '} private sealed partial class DeferredPump {'
    Pick ModReceivePump 'DeferredDatagram deferredDatagrams DrainDeferredDatagram InnerTypeOf' DatagramReceiveFlow
    '} } }'
) -join "`n"
$sources = @($inputs | Where-Object Path -cin $whole) + @(
    [pscustomobject]@{Path='Projection'; Text=$projection}
    [pscustomobject]@{Path='WorldDeliveryProbe.cs'; Text=[IO.File]::ReadAllText("$PSScriptRoot/WorldDeliveryProbe.cs")}
)
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
if ($Baseline) { $parse = $parse.WithPreprocessorSymbols([string[]]@('BASELINE')) }
$trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@($sources | ForEach-Object {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($_.Text,$parse,$_.Path)
})
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(Get-ChildItem "$PSHOME/ref/*.dll" | ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName) })
$settings = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release)
$compiler = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('WorldDelivery',$trees,$refs,$settings)
$stream = [IO.MemoryStream]::new()
$emit = $compiler.Emit($stream)
if (!$emit.Success) { throw (($emit.Diagnostics | Where-Object Severity -eq Error | Select-Object -First 35) -join "`n") }
$type = [Reflection.Assembly]::Load($stream.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true)
$stream.Dispose()
"source=$version; pid=$PID; CLR=$([Environment]::Version); arch=$([Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture); Roslyn=$([Microsoft.CodeAnalysis.CSharp.CSharpCompilation].Assembly.GetName().Version); C#5 Release; DOTNET_TieredCompilation=0; GC_server=$([Runtime.GCSettings]::IsServerGC)"
$type::Behavior()
'behavior PASS: envelope, generation, seat, floor, held/deferred, reentry, batch, relay, goop gap/replay, laser lifecycle/retry'
[GC]::Collect()
[GC]::WaitForPendingFinalizers()
[GC]::Collect()
$type::Measure()
