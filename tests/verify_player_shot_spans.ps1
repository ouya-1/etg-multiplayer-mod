param(
    [Parameter(Mandatory)][string]$Run,
    [Parameter(Mandatory)][string]$Out,
    [switch]$IdentityProbe
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$Run = (Resolve-Path -LiteralPath $Run).Path
$Out = [IO.Path]::GetFullPath($Out)
if (Test-Path -LiteralPath $Out) { throw "Refusing to overwrite evidence: $Out" }
$project = Split-Path -Parent $PSScriptRoot
function Identity([string]$Path) {
    [ordered]@{path=$Path;sha256=(Get-FileHash -LiteralPath $Path).Hash}
}
$parser = @(foreach ($name in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
    $path = Join-Path $project "tools/sync_audit/bin/Debug/net8.0/$name.dll"
    Add-Type -Path $path
    Identity $path
})
$roots = @{}
$texts = @{}
foreach ($name in @('EtgMultiplayerPlayerShots.cs', 'EtgMultiplayerProjectiles.cs',
    'EtgMultiplayerWorld.cs', 'EtgMultiplayerMod.cs', 'EtgMultiplayerIdentity.cs',
    'EtgMultiplayerSession.cs', 'EtgMultiplayerCombat.cs', 'EtgMultiplayerBlanks.cs')) {
    $texts[$name] = [IO.File]::ReadAllText((Join-Path $Run $name))
    $roots[$name] = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($texts[$name]).GetRoot()
}
function Method([string]$File, [string]$Name) {
    $nodes = @($roots[$File].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq $Name -and $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    })
    if ($nodes.Count -ne 1) { throw "Source method contract is not unique: $File $Name" }
    $nodes[0]
}
$expected = [Collections.Generic.List[object]]::new()
$generated = [Text.StringBuilder]::new()
$null = $generated.Append("using System;`nusing System.Collections.Generic;`nusing UnityEngine;`n")
$null = $generated.Append("namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n")
function Expect-Span([string]$File, $Node, [string]$Name, [string]$Kind = 'member', [int]$Length = -1) {
    if ($Length -lt 0) { $Length = $Node.Span.Length }
    $expected.Add([ordered]@{
        source=(Identity (Join-Path $Run $File));member=$Name;kind=$Kind
        start=$Node.Span.Start;length=$Length;generatedStart=$generated.Length
    })
    $null = $generated.Append($texts[$File].Substring($Node.Span.Start, $Length)).Append("`n")
}
function Expect-Method([string]$File, [string]$Name) {
    Expect-Span $File (Method $File $Name) $Name
}
function Expect-Field([string]$File, [string]$Name) {
    $nodes = @($roots[$File].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and
        $_.Declaration.Variables.Identifier.ValueText -ccontains $Name
    })
    if ($nodes.Count -ne 1) { throw "Source field contract is not unique: $File $Name" }
    Expect-Span $File $nodes[0] $Name
}
$shots = 'EtgMultiplayerPlayerShots.cs'
$limit = (Method $shots 'InstallPlayerShotHooks').Span.Start
foreach ($node in $roots[$shots].DescendantNodes()) {
    if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and
        $node.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $node.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and $node.Span.Start -lt $limit) {
        $name = if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            $node.Declaration.Variables.Identifier.ValueText -join ','
        } else { $node.Identifier.ValueText }
        Expect-Span $shots $node $name
    }
}
foreach ($name in @('PlayerShotKey', 'CaptureLocalPlayerShot', 'ReadLocalPlayerShot',
    'BuildPlayerShotPacket', 'SendPlayerShots', 'ShotDropLog', 'ShotMakeLog',
    'ValidatePlayerShotFrames', 'ReadPlayerShotFrame', 'HandlePlayerShots',
    'RelayPlayerShotPacket', 'ForgetLocalPlayerShot', 'HandlePlayerShotEnds',
    'DestroyTeammateShot', 'TickPlayerShots', 'TickTeammateShots', 'TickTeammateShot',
    'ClearPlayerShotState')) { Expect-Method $shots $name }
if (Test-Path -LiteralPath (Join-Path $Run 'EtgMultiplayerPlayerShotProduction.cs')) {
    Expect-Method $shots 'CapturePlayerShotNative'
}
$network = @($roots['EtgMultiplayerProjectiles.cs'].DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
    $_.Identifier.ValueText -ceq 'NetworkProjectile' -and
    $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
})
if ($network.Count -ne 1) { throw 'Source NetworkProjectile contract is not unique.' }
Expect-Span 'EtgMultiplayerProjectiles.cs' $network[0] 'NetworkProjectile'
Expect-Field 'EtgMultiplayerProjectiles.cs' 'ProjectileSnapshotInterval'
foreach ($name in @('WrapWithScope', 'WrapWorldPacket', 'SendWorldPacket',
    'BroadcastWorldPacket', 'HandleWorldEnvelope')) { Expect-Method 'EtgMultiplayerWorld.cs' $name }
foreach ($name in @('MsgWorldEnvelope', 'MsgEnemyRequest', 'WorldEnvelopeSize',
    'worldPacketsDroppedNoSession')) { Expect-Field 'EtgMultiplayerWorld.cs' $name }
foreach ($name in @('Magic', 'MaxPeers', 'MsgPlayerState', 'MsgEnemyRemove')) {
    Expect-Field 'EtgMultiplayerMod.cs' $name
}
Expect-Field 'EtgMultiplayerIdentity.cs' 'ProtocolRevision'
Expect-Method 'EtgMultiplayerIdentity.cs' 'ReleasePeerOrigin'
Expect-Method 'EtgMultiplayerSession.cs' 'RemoveRemotePlayer'
Expect-Method 'EtgMultiplayerCombat.cs' 'IsFinite'
Expect-Method 'EtgMultiplayerBlanks.cs' 'FindPeerBySlot'
if ($IdentityProbe) {
    foreach ($name in @('MsgHeartbeat', 'MsgIdentity', 'MsgSlotAssign', 'MsgSessionStart',
        'MsgFloorSync', 'MsgLeaveSession', 'PacketSize', 'HeartbeatDatagramCountSize',
        'HeartbeatPingSize', 'HeartbeatPingTableSize', 'FlagFlipX', 'FlagBodyHidden',
        'FlagStealthed', 'FlagAltCostume')) { Expect-Field 'EtgMultiplayerMod.cs' $name }
    foreach ($name in @('MsgRoster', 'MsgReject', 'RejectReasonContentManifest',
        'RejectReasonProtocol', 'MaxLobbyCharacterIdentity', 'PeerTimeout', 'rosterRevision',
        'lastRosterRevision', 'lastRosterEpoch', 'hasRosterRevision')) {
        Expect-Field 'EtgMultiplayerSession.cs' $name
    }
    Expect-Field 'EtgMultiplayerIdentity.cs' 'MsgHello'
    foreach ($name in @('HandlePacket', 'IsPlayerPacket', 'ApplyRemotePlayerPacket',
        'RelayPlayerPacket', 'BroadcastRoster', 'ApplyRoster', 'ApplyEnvelopedRemotePose')) {
        Expect-Method 'EtgMultiplayerSession.cs' $name
    }
    foreach ($name in @('ReadParticipantId', 'BuildIdentityPacket')) {
        Expect-Method 'EtgMultiplayerIdentity.cs' $name
    }
    foreach ($name in @('BuildPacket', 'WritePacketHeader')) { Expect-Method 'EtgMultiplayerMod.cs' $name }
    $shape = Method 'EtgMultiplayerMod.cs' 'IsCompletePacket'
    $switch = @($shape.Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax]
    })
    if ($switch.Count -ne 1) { throw 'Source shape switch contract is not unique.' }
    $null = $generated.Append("private static bool IdentityControlShape(byte[] data) {`n")
    foreach ($statement in $shape.Body.Statements) {
        if ($statement -eq $switch[0]) { break }
        Expect-Span 'EtgMultiplayerMod.cs' $statement 'shape-preamble' 'shape-statement'
    }
    $null = $generated.Append("switch (data[4]) {`n")
    $labels = [Collections.Generic.List[string]]::new()
    foreach ($section in $switch[0].Sections) {
        $selected = @($section.Labels | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.CaseSwitchLabelSyntax] -and
            $_.Value.ToString() -cin @('MsgIdentity', 'MsgHeartbeat', 'MsgRoster')
        })
        if ($selected.Count -eq 0) { continue }
        foreach ($label in $selected) {
            $labels.Add($label.Value.ToString())
            Expect-Span 'EtgMultiplayerMod.cs' $label $label.Value.ToString() 'shape-label'
        }
        foreach ($statement in $section.Statements) {
            Expect-Span 'EtgMultiplayerMod.cs' $statement 'shape-result' 'shape-statement'
        }
    }
    if ($labels.Count -ne 3 -or @($labels | Sort-Object -Unique).Count -ne 3) {
        throw 'Identity shape projection must contain each of the three control labels exactly once.'
    }
    $null = $generated.Append("default: throw new InvalidOperationException(`"Outside identity shape fixture.`"); } }`n")
}
$hostRoute = Method 'EtgMultiplayerWorld.cs' 'HandleClientWorldPacket'
$null = $generated.Append("private void HandleClientWorldPacket(byte[] packet, PeerHandle source) {`n")
# The skipped statement is the audio ACK arm, not a shot admission condition.
if ($hostRoute.Body.Statements[3].Condition.ToString() -cne 'packet[4] == AuthoredAudioDeliveryWire.AckMessage') {
    throw 'Host projection would omit a different statement.'
}
foreach ($index in @(0, 1, 2, 4, 5)) {
    Expect-Span 'EtgMultiplayerWorld.cs' $hostRoute.Body.Statements[$index] "host-admission-$index" 'dispatch-statement'
}
foreach ($name in @('MsgPlayerShots', 'MsgPlayerShotEnds')) {
    $nodes = @($hostRoute.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
        $_.Condition.ToString() -ceq "packet[4] == $name"
    })
    if ($nodes.Count -ne 1) { throw "Source host dispatch contract is not unique: $name" }
    Expect-Span 'EtgMultiplayerWorld.cs' $nodes[0] "host-$name" 'dispatch-arm' ($nodes[0].Statement.Span.End - $nodes[0].Span.Start)
}
$null = $generated.Append("}`nprivate void HandleWorldPacket(byte[] data, PeerHandle from) {`n")
$client = Method 'EtgMultiplayerMod.cs' 'HandleWorldPacket'
$type = @($client.Body.Statements | Where-Object { $_.ToString() -ceq 'byte type = data[4];' })
if ($type.Count -ne 1) { throw 'Source client type contract is not unique.' }
Expect-Span 'EtgMultiplayerMod.cs' $type[0] 'client-type' 'dispatch-statement'
foreach ($name in @('MsgPlayerShots', 'MsgPlayerShotEnds')) {
    $nodes = @($client.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
        $_.Condition.ToString() -ceq "type == $name"
    })
    if ($nodes.Count -ne 1) { throw "Source client dispatch contract is not unique: $name" }
    Expect-Span 'EtgMultiplayerMod.cs' $nodes[0] "client-$name" 'dispatch-arm' ($nodes[0].Statement.Span.End - $nodes[0].Span.Start)
}
$null = $generated.Append("}`n} }`n")
$generatedPath = Join-Path $Run 'PlayerShotProductPaths.cs'
$manifestPath = Join-Path $Run 'spans.json'
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
if (-not [string]::Equals([IO.File]::ReadAllText($generatedPath), $generated.ToString(),
    [StringComparison]::Ordinal)) { throw 'Generated code differs from complete source projection.' }
if ($manifest.members.Count -ne $expected.Count) { throw 'Source span manifest member count differs.' }
for ($i = 0; $i -lt $expected.Count; $i++) {
    $row = $manifest.members[$i]
    $wanted = $expected[$i]
    foreach ($property in @('member', 'kind', 'start', 'length', 'generatedStart')) {
        if ($row.$property -cne $wanted[$property]) { throw "Source span manifest differs: $i $property" }
    }
    if ($row.source.path -cne $wanted.source.path -or $row.source.sha256 -cne $wanted.source.sha256) {
        throw "Source span identity differs: $i"
    }
}
$generatedIdentity = Identity $generatedPath
if ($manifest.generated.path -cne $generatedIdentity.path -or
    $manifest.generated.sha256 -cne $generatedIdentity.sha256) { throw 'Generated source identity differs.' }
if ($manifest.parser.Count -ne $parser.Count) { throw 'Source parser input count differs.' }
for ($i = 0; $i -lt $parser.Count; $i++) {
    if ($manifest.parser[$i].path -cne $parser[$i].path -or
        $manifest.parser[$i].sha256 -cne $parser[$i].sha256) { throw "Source parser identity differs: $i" }
}
[ordered]@{
    status='PASS_EXACT_SOURCE_PROJECTION_NOT_NATIVE';contractVersion=$(if ($IdentityProbe) { 2 } else { 1 })
    identityProbe=[bool]$IdentityProbe
    memberCount=$expected.Count;verifier=(Identity $PSCommandPath);parser=$parser
    manifest=(Identity $manifestPath);generated=$generatedIdentity;members=@($expected)
} | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $Out -Encoding utf8NoBOM
Write-Output "PLAYER_SHOT_SOURCE_PROJECTION members=$($expected.Count) out=$Out"
