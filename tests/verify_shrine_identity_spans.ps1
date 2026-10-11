param(
    [Parameter(Mandatory)][string]$Run,
    [Parameter(Mandatory)][string]$Out,
    [string]$Manifest = ''
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$Run = (Resolve-Path -LiteralPath $Run).Path
$Out = [IO.Path]::GetFullPath($Out)
if (Test-Path -LiteralPath $Out) { throw "Refusing to overwrite evidence: $Out" }
if (-not $Manifest) { $Manifest = Join-Path $Run 'spans.json' }
$Manifest = (Resolve-Path -LiteralPath $Manifest).Path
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
foreach ($name in @('EtgMultiplayerIdentity.cs', 'EtgMultiplayerSession.cs', 'EtgMultiplayerMod.cs')) {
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
function Expect-Span([string]$File, $Node, [string]$Name, [string]$Kind = 'member') {
    $expected.Add([ordered]@{
        source=(Identity (Join-Path $Run $File));member=$Name;kind=$Kind
        start=$Node.Span.Start;length=$Node.Span.Length;generatedStart=$generated.Length
    })
    $null = $generated.Append($texts[$File].Substring($Node.Span.Start, $Node.Span.Length)).Append("`n")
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
foreach ($name in @('Magic', 'PacketSize', 'MsgIdentity')) { Expect-Field 'EtgMultiplayerMod.cs' $name }
foreach ($name in @('MsgRoster', 'MaxLobbyCharacterIdentity', 'PeerTimeout', 'rosterRevision',
    'lastRosterRevision', 'lastRosterEpoch', 'hasRosterRevision')) {
    Expect-Field 'EtgMultiplayerSession.cs' $name
}
foreach ($name in @('ReadParticipantId', 'BuildIdentityPacket')) {
    Expect-Span 'EtgMultiplayerIdentity.cs' (Method 'EtgMultiplayerIdentity.cs' $name) $name
}
foreach ($name in @('BroadcastRoster', 'ApplyRoster', 'RemoveRemotePlayer')) {
    Expect-Span 'EtgMultiplayerSession.cs' (Method 'EtgMultiplayerSession.cs' $name) $name
}
foreach ($name in @('BuildPacket', 'WritePacketHeader')) {
    Expect-Span 'EtgMultiplayerMod.cs' (Method 'EtgMultiplayerMod.cs' $name) $name
}
$shape = Method 'EtgMultiplayerMod.cs' 'IsCompletePacket'
$switch = @($shape.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax]
})
if ($switch.Count -ne 1) { throw 'Source shape switch contract is not unique.' }
$null = $generated.Append("private static bool IsCompletePacket(byte[] data) {`n")
foreach ($statement in $shape.Body.Statements) {
    if ($statement -eq $switch[0]) { break }
    Expect-Span 'EtgMultiplayerMod.cs' $statement 'shape-preamble' 'shape-statement'
}
$null = $generated.Append("switch (data[4]) {`n")
$labels = [Collections.Generic.List[string]]::new()
foreach ($section in $switch[0].Sections) {
    $selected = @($section.Labels | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.CaseSwitchLabelSyntax] -and
        $_.Value.ToString() -cin @('MsgIdentity', 'MsgRoster')
    })
    if ($selected.Count -eq 0) { continue }
    if ($section.Labels.Count -ne 1 -or $selected.Count -ne 1) {
        throw 'Identity shape arm must have exactly one complete selected label.'
    }
    $label = $selected[0]
    $labels.Add($label.Value.ToString())
    Expect-Span 'EtgMultiplayerMod.cs' $label $label.Value.ToString() 'shape-label'
    foreach ($statement in $section.Statements) {
        Expect-Span 'EtgMultiplayerMod.cs' $statement 'shape-result' 'shape-statement'
    }
}
if ($labels.Count -ne 2 -or @($labels | Sort-Object -Unique).Count -ne 2) {
    throw 'Identity shape projection must contain each control label exactly once.'
}
$null = $generated.Append("default: throw new InvalidOperationException(`"Outside shrine identity shape fixture.`"); } }`n} }`n")
$generatedPath = Join-Path $Run 'ShrineIdentityProductPaths.cs'
$manifestData = Get-Content -LiteralPath $Manifest -Raw | ConvertFrom-Json
if (-not [string]::Equals([IO.File]::ReadAllText($generatedPath), $generated.ToString(),
    [StringComparison]::Ordinal)) { throw 'Generated code differs from complete source projection.' }
if ($manifestData.members.Count -ne $expected.Count) { throw 'Source span manifest member count differs.' }
for ($i = 0; $i -lt $expected.Count; $i++) {
    $row = $manifestData.members[$i]
    $wanted = $expected[$i]
    foreach ($property in @('member', 'kind', 'start', 'length', 'generatedStart')) {
        if ($row.$property -cne $wanted[$property]) { throw "Source span manifest differs: $i $property" }
    }
    if ($row.source.path -cne $wanted.source.path -or $row.source.sha256 -cne $wanted.source.sha256) {
        throw "Source span identity differs: $i"
    }
}
$generatedIdentity = Identity $generatedPath
if ($manifestData.generated.path -cne $generatedIdentity.path -or
    $manifestData.generated.sha256 -cne $generatedIdentity.sha256) { throw 'Generated source identity differs.' }
if ($manifestData.parser.Count -ne $parser.Count) { throw 'Source parser input count differs.' }
for ($i = 0; $i -lt $parser.Count; $i++) {
    if ($manifestData.parser[$i].path -cne $parser[$i].path -or
        $manifestData.parser[$i].sha256 -cne $parser[$i].sha256) { throw "Source parser identity differs: $i" }
}
[ordered]@{
    status='PASS_EXACT_SOURCE_PROJECTION_NOT_NATIVE';contractVersion=1;identityExecution='product'
    memberCount=$expected.Count;verifier=(Identity $PSCommandPath);parser=$parser
    manifest=(Identity $Manifest);generated=$generatedIdentity;members=@($expected)
} | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $Out -Encoding utf8NoBOM
Write-Output "SHRINE_IDENTITY_SOURCE_PROJECTION members=$($expected.Count) out=$Out"
