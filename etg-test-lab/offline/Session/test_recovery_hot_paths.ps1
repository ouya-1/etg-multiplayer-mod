#requires -Version 7
param([string]$Baseline, [switch]$BaselineOnly, [ValidateRange(1,11)][int]$Rounds = 5)
$ErrorActionPreference = 'Stop'
if ($BaselineOnly -and !$Baseline) { throw '-BaselineOnly requires -Baseline <git revision>' }
if ($env:DOTNET_TieredCompilation -ne '0') {
    if ($Baseline) { throw 'Set DOTNET_TieredCompilation=0 before starting pwsh -NoProfile with -Baseline.' }
    $prior = $env:DOTNET_TieredCompilation
    try {
        $env:DOTNET_TieredCompilation = '0'
        & "$PSHOME/pwsh.exe" -NoProfile -NonInteractive -File $PSCommandPath -Rounds $Rounds
        if ($LASTEXITCODE) { throw "Recovery probe failed: $LASTEXITCODE" }
    } finally { $env:DOTNET_TieredCompilation = $prior }
    return
}
$repo = (Resolve-Path "$PSScriptRoot/../../..").Path
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(Get-ChildItem "$PSHOME/ref/*.dll" | ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName) })
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release)

function Source([string]$unit) {
    $path = if ($unit.EndsWith('.cs')) { "src/$unit" } else { 'src/' + ($unit -replace '/([^/]+)$','/EtgMultiplayer$1.cs') }
    if (!$revision) { return [IO.File]::ReadAllText((Join-Path $repo $path)) }
    $text = git -C $repo cat-file blob "${revision}:$path"
    if ($LASTEXITCODE) { throw "Missing ${revision}:$path" }
    $text -join "`n"
}
function Parts($owner, [string[]]$names) {
    foreach ($name in $names) {
        $node = @($owner.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $name -cin @($_.Declaration.Variables.Identifier.ValueText) })
        if ($node.Count -ne 1) { throw "Expected one $($owner.Identifier).$name" }
        $node[0].ToString()
    }
}
function Probe([string]$revision) {
    $trees = foreach ($unit in 'Session/RecoveryJournal','Session/RecoveryFileWriter','Session/ClientRecoveryProgressCore','Networking/ProjectileWire','Networking/MeterWire',
        'Session/CheckpointDeflate','Session/UdpConnectTarget','Networking/PickupWire.cs','Gameplay/ItemsAndOther/Coop/HostCheckpointHandoffCore') {
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Source $unit),$parse,$unit)
    }
    $units = @{}
    foreach ($unit in 'World/Rooms','World/MapTeleport','World/NpcShopRecovery','World/RoomAdmission',
        'Networking/Protocol','Networking/Transport','Networking/SteamLobby','Gameplay/ItemsAndOther/Loot/Pickups','Session/RecoveryState','Session/RecoveryCompletion',
        'Session/CheckpointTransfer','Session/Reconnect','Session/HostCheckpointState','Gameplay/ItemsAndOther/Coop/HostContinuation','Gameplay/ItemsAndOther/Coop/Vitals',
        'Gameplay/ItemsAndOther/Runtime/BaselineTransfer','Gameplay/ItemsAndOther/UI/MinimapCoopRules') {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Source $unit),$parse,$unit)
        if ($tree.GetRoot().ContainsDiagnostics) { throw ($tree.GetDiagnostics() -join '; ') }
        $units[($unit.Split('/')[-1])] = $tree.GetRoot().Members[0]
    }
    $transfer = $units.CheckpointTransfer.Members[0]
    $completion = $units.RecoveryCompletion.Members[0]
    $projection = @(
        'using System; using System.IO; using System.Net; using System.Text; using System.Reflection; using System.Linq.Expressions;'
        'using System.Runtime.InteropServices; using System.Collections.Generic; using System.Security.Cryptography; using UnityEngine;'
        'namespace EtgMultiplayer {'
        $units.CheckpointTransfer.Usings.ToString()
        Parts $units.Transport @('SendResult','PeerHandle','IPeerCongestionProbe')
        Parts $units.BaselineTransfer 'CheckpointRetryPolicy'
        'static class SteamJoinTargets {'
        Parts ($units.SteamLobby.Members | Where-Object { $_.Identifier.ValueText -ceq 'SteamJoinTargets' }) @('MinLobbyDigits','MaxLobbyDigits','PeerPrefix','IsDecimalSteamId','IsSteamPeerAddress')
        '}'
        'static class WireProtocol {'
        Parts ($units.Protocol.Members | Where-Object { $_.Identifier.ValueText -ceq 'WireProtocol' }) @('Revision','CompatibilityRevision','Magic','MaxPeers')
        '} static class EnvelopeCodec {'
        Parts ($units.Protocol.Members | Where-Object { $_.Identifier.ValueText -ceq 'EnvelopeCodec' }) 'ReadGuid'
        '} static class MinimapCoopRules {'
        Parts $units.MinimapCoopRules.Members[0] 'ShouldBlockClientRemoteTeleporterByNetworkState'
        '} static class CheckpointTransferFlow {'
        foreach ($member in $transfer.Members) {
            if ($member.Identifier.ValueText -ceq 'LocalCheckpointQuiet') { break }
            $member.ToString()
        }
        Parts $transfer @('LocalCheckpointQuiet','HostCheckpointQuiet','HandleCheckpointPacket','ReleaseClientCheckpoint','CancelCheckpointTransactions','TickCheckpointBarrier','CompleteCheckpointBarrier')
        '} public partial class EtgMultiplayerPlugin {'
        Parts $units.RoomAdmission.Members[0] @('CheckpointReceiver','CheckpointSender','ClientCheckpointBarrier')
        Parts $units.HostCheckpointState.Members[0] 'MaxCheckpointPlayerBytes'
        Parts $units.Rooms.Members[0] @('NetworkRoom','NetworkRoomKey','ReconcileRoomMapTeleport','IsNetworkRoomSealedOrOccupied','MapTeleportRoomOpen','IsNetworkRoomAuthoritativelyCleared')
        $map = $units.MapTeleport.Members[0].Members
        foreach ($member in $map) {
            if ('mapTeleportTargetField' -cin @($member.Declaration.Variables.Identifier.ValueText)) { break }
            $member.ToString()
        }
        $start = $map | Where-Object { $_.Identifier.ValueText -ceq 'MapPadLookupMetricsCore' }
        $map | Where-Object { $_.SpanStart -ge $start.SpanStart } | ForEach-Object { $_.ToString() }
        Parts $units.NpcShopRecovery.Members[0] @('NpcShopPersonal','NpcShopRecovery','NpcShopState','NpcShopSlot','CaptureNpcShopRecovery')
        Parts $units.RecoveryState.Members[0] @('MaxRecoveryBytes','RecoveryMagic','RecoveryFormat','HostCheckpointFormat','ClientJournalFormat',
            'RecoveryPersistSeconds','ClientRecoveryPersistInterval','RecoveryBodyFormat','PackRecoveryFile','UnpackRecoveryFile','WriteRecoveryFile',
            'RecoveryInventory','RequireRecovery','ValidateRecoveryInventory','WriteRecoveryEquipment','ReadRecoveryEquipment','EncodeRecoveryInventory','DecodeRecoveryInventory')
        Parts $units.Reconnect.Members[0] @('ReconnectTailState','reconnectTailState','ClientRecoverySaveResult','CompleteClientRecoveryWrite','SaveClientRecovery','TickClientRecoveryPersistence')
        Parts $units.Vitals.Members[0] @('VitalsCoreSize','VitalsRecordSize','VitalsEquipBytes','PlayerVitals','WriteVitalsCore','WriteVitalsRecord')
        Parts $completion @('RecoveryDrop','ClientRecoveryJournal','ClientJournalCodecPort','EncodeClientJournal','DecodeClientJournal')
        Parts $units.Pickups.Members[0] @('MsgPickupAck','PickupWireBytes','BuildPickupControl','pendingRecoveryPickupAcks','AcknowledgeDurablePickupGrants')
        'private static void ValidateAddress(ClientRecoveryJournal journal) {'
        $validation = $completion.Members | Where-Object { $_.Identifier.ValueText -ceq 'ValidateClientJournal' }
        $validation.Body.Statements[0..2] | ForEach-Object { $_.ToString() }
        '}'
        Parts $units.HostContinuation.Members[0] @('TickHostCheckpoints','pendingHostCheckpoint','availableHostCheckpoint','hostCheckpointRetry')
        '}}'
    ) -join "`n"
    $trees += [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($projection,$parse,'production')
    foreach ($fixture in 'RecoveryHotPaths','RecoveryHotPathPorts') {
        $trees += [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot/$fixture.cs"),$parse,$fixture)
    }
    $compiler = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('RecoveryProbe' + [Guid]::NewGuid().ToString('N'),[Microsoft.CodeAnalysis.SyntaxTree[]]$trees,$refs,$options)
    $stream = [IO.MemoryStream]::new()
    try {
        $emit = $compiler.Emit($stream)
        if (!$emit.Success) { throw (($emit.Diagnostics | Where-Object Severity -eq Error | Select-Object -First 25) -join "`n") }
        $type = [Reflection.Assembly]::Load($stream.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true)
    } finally { $stream.Dispose() }
    "source=$($revision ? $revision : 'candidate') pid=$PID CLR=$([Environment]::Version) Roslyn=$([Microsoft.CodeAnalysis.CSharp.CSharpCompilation].Assembly.GetName().Version) C#5 Release rounds=$Rounds tiered=$env:DOTNET_TieredCompilation"
    $type::Run($Rounds,[bool]$revision)
}
if ($Baseline) {
    $commit = git -C $repo rev-parse --verify --end-of-options "${Baseline}^{commit}"
    if ($LASTEXITCODE) { throw 'Invalid baseline' }
    Probe $commit
}
if (!$BaselineOnly) { Probe '' }
