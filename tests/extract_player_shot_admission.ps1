param(
    [Parameter(Mandatory)][string]$Source,
    [Parameter(Mandatory)][string]$Prefix,
    [Parameter(Mandatory)][string]$Out,
    [switch]$Recovery,
    [switch]$MeshOwner
)
$ErrorActionPreference = 'Stop'
foreach ($name in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
    Add-Type -Path (Join-Path $PSHOME "$name.dll")
}
$members = [ordered]@{
    'EtgMultiplayerIdentity.cs' = @('HandleParticipantHello', 'BuildSlotAssignment', 'BindPeerOrigin',
        'ReleasePeerOrigin', 'ReadParticipantId', 'ParticipantSlotReserved')
    'EtgMultiplayerSession.cs' = @('DropConnection', 'DiscardConnectionWork', 'MsgReject',
        'RejectReasonContentManifest', 'RejectReasonProtocol', 'PeerTimeout')
    'EtgMultiplayerMod.cs' = @('NextFreeSlot', 'BuildPacket', 'WritePacketHeader', 'MsgSlotAssign', 'PacketSize')
}
if ($Recovery) {
    $members['EtgMultiplayerReconnect.cs'] = @('BuildRecoveryHandshake', 'HandleRecoveryHandshake',
        'MsgRecoveryHandshake', 'RecoveryHandshakeNonceOffset', 'RecoveryHandshakeSize')
    $members['EtgMultiplayerVitals.cs'] = @('RecoveryHandshakeVitalsOffset')
}
if ($MeshOwner) {
    $members['EtgMultiplayerSession.cs'] += @('HandlePeerLeaveRequest', 'ReleaseDepartedSeat')
}
$text = [Text.StringBuilder]::new("using System;`nusing System.Collections.Generic;`nusing UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n")
$spans = @()
foreach ($file in $members.Keys) {
    $path = Join-Path $Source "$Prefix$file"
    $sourceText = [IO.File]::ReadAllText($path)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($sourceText)
    foreach ($name in $members[$file]) {
        $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin' -and
            (($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq $name) -or
             ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -contains $name))
        })
        if ($nodes.Count -eq 0) { throw "Product member missing: $file $name" }
        foreach ($node in $nodes) {
            $null = $text.AppendLine($sourceText.Substring($node.Span.Start, $node.Span.Length))
            $spans += [ordered]@{ file = $file; member = $name; line = $tree.GetLineSpan($node.Span).StartLinePosition.Line + 1 }
        }
    }
}
$null = $text.AppendLine('} }')
[IO.File]::WriteAllText($Out, $text.ToString(), [Text.UTF8Encoding]::new($false))
[IO.File]::WriteAllText("$Out.members.json", ($spans | ConvertTo-Json -Depth 4))
