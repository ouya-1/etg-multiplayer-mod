#requires -Version 7.0
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$src = Join-Path $PSScriptRoot '../../../src'
$whole = @(
    foreach ($unit in 'Protocol','ReliableStream','Transport','TransportPolicy','StateCoalesce','ProjectileWire',
        'EnemyHitBatchAckWire','TeamEntryWire','CompatShotShellWire','PacketSlice','PacketInput') {
        Join-Path $src "Networking/EtgMultiplayer$unit.cs"
    }
    Join-Path $src 'Networking/PacketEntry.cs'
    Join-Path $src 'Networking/WorldEnvelopeReceiver.cs'
)
$index = New-TestInputIndex -SourceFiles @(
    Join-Path $src 'Gameplay/ItemsAndOther/Runtime/EtgMultiplayerCompatBeamRelay.cs'
    Join-Path $src 'Gameplay/ItemsAndOther/Items/EtgMultiplayerActiveEffectFeedback.cs'
    Join-Path $src 'Presentation/EtgMultiplayerPlayerMeshes.cs'
    Join-Path $src 'Networking/EtgMultiplayerPacketValidation.cs'
    Join-Path $src 'Networking/EtgMultiplayerPacketCombat.cs'
)
$codec = (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.CompatBeamMeshCodec').Node
$combat = (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.CombatPacketRules').Node
$validate = $combat.Members | Where-Object { $_.Identifier.ValueText -ceq 'TryValidate' }
$mesh = @($validate.Body.Statements.Sections | Where-Object { $_.Labels.Value.ToString() -ceq 'Port.MsgPlayerMesh' })
if ($mesh.Count -ne 1) { throw 'Expected one player mesh validation route' }
$source = @(
    'using System; using System.Collections.Generic; namespace EtgMultiplayer { using Port = EtgMultiplayerPlugin.CombatPacketAccess;'
    'public partial class EtgMultiplayerPlugin {'
    (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.EtgMultiplayerPlugin.MsgPlayerMesh').Source
    'internal static class CombatPacketAccess {'
    (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.EtgMultiplayerPlugin.CombatPacketAccess.MsgPlayerMesh').Source
    '} }'
    (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.CompatBeamMeshWire').Source
    (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.RemoteTrailBindingBook').Source
    'internal static class CompatBeamMeshCodec {'
    foreach ($name in 'AssociatedKind','AssociationTail','AssociationRole','PacketLength','AssociationShape',
        'TryWrapTrail','TryNormalizeTrail','TrailPacket','TryReadRoute','TryPeekPacketKind','ReadUInt16','ReadUInt32','WriteUInt32') {
        $nodes = @($codec.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if ($nodes.Count -ne 1) { throw "Expected one CompatBeamMeshCodec.$name" }
        $nodes[0].ToString()
    }
    '} internal static class PacketValidationDispatcher {'
    foreach ($name in 'TryReadPacketOpcode','TryValidatePacketRange','TryValidatePacketShape') {
        (Get-TestMember -Index $index -TypeName 'EtgMultiplayer.PacketValidationDispatcher' -Kind Method -Name $name).Source
    }
    'static bool TryValidatePacketCore(byte[] data,int offset,int length,byte opcode,PacketEntry entry,out bool valid) { switch (opcode) {'
    $mesh[0].ToString()
    'default: throw new NotSupportedException("Not a player mesh"); } } } }'
) -join "`n"
$inputs = @(
    foreach ($file in $whole) { @{ Path=$file; Text=[IO.File]::ReadAllText($file) } }
    @{ Path='Trail.cs'; Text=$source }
)
$compilation = (New-TestInputIndex -VirtualSource $inputs).Compilation
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(
    foreach ($file in 'mscorlib.dll','System.dll','System.Core.dll') {
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $framework $file))
    }
)
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$stream = [IO.MemoryStream]::new()
try {
    $result = $compilation.WithReferences($refs).WithOptions($options).WithAssemblyName('AssocTrail').Emit($stream)
    if (!$result.Success) { throw ($result.Diagnostics -join "`n") }
    return ,$stream.ToArray()
} finally { $stream.Dispose() }
