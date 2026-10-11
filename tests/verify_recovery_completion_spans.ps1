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
$inputs = Join-Path $Run 'inputs'
$generatedPath = Join-Path $inputs 'CompletionProductMembers.cs'
if (-not $Manifest) { $Manifest = "$generatedPath.identity.json" }
$Manifest = (Resolve-Path -LiteralPath $Manifest).Path
$project = Split-Path -Parent $PSScriptRoot
function Identity([string]$Path) {
    [ordered]@{path=$Path;sha256=(Get-FileHash -LiteralPath $Path).Hash}
}
$parser = @(foreach ($name in @('Microsoft.CodeAnalysis.CSharp', 'Microsoft.CodeAnalysis')) {
    $path = Join-Path $project "tools/sync_audit/bin/Debug/net8.0/$name.dll"
    Add-Type -Path $path
    Identity $path
})
$members = @{
    'EtgMultiplayerMod.cs' = @('Magic')
    'EtgMultiplayerIdentity.cs' = @('ProtocolRevision')
    'EtgMultiplayerReconnect.cs' = @('MsgRecoveryHandshake', 'RecoveryHandshakeSize', 'RecoveryInput',
        'RecoveryHandshakeNonceOffset', 'ClientRecoveryHandshake', 'clientRecoveryHandshake',
        'ClientInventoryPreparation', 'ClearClientInventoryPreparation', 'ReleaseRecoveryProtection',
        'RecoveryHandshakeOwnerReady', 'ClientRecoveryHandshakeCurrent', 'SendClientRecoveryHandshake',
        'ClientRecoveryHandshakeMatches', 'BuildRecoveryHandshake', 'HandleRecoveryHandshake',
        'TickClientRecovery', 'ResetCurrentClientForReconnect')
    'EtgMultiplayerHostContinuation.cs' = @('TickClientHostContinuation', 'ResetClientHostContinuation')
    'EtgMultiplayerLifecycle.cs' = @('CoopDownInput', 'CoopResultsInput', 'LifePhaseAlive', 'LifePhaseDowned',
        'LifePhaseRecovering', 'LifeReasonNone', 'LifeProfileNone', 'CoopLife', 'ProtectCoopPlayer',
        'ApplyLocalDowning', 'RestoreCoopPlayer', '?ValidateCoopNative', '?ApplyCoopDowningNative',
        '?RestoreCoopPlayerNative')
    'EtgMultiplayerRecoveryCommit.cs' = @('CopyRecoveryVitals', 'RecoveryVitalsSame')
    'EtgMultiplayerVitals.cs' = @('VitalsCoreSize', 'RecoveryHandshakeVitalsOffset', 'RecoveryHandshakeTailOffset',
        'PlayerVitals', 'WriteVitalsCoreRecord', 'WriteVitalsCore', 'ReadVitalsCoreRecord', 'ReadVitalsCore')
}
$expected = [Collections.Generic.List[object]]::new()
$declarations = [Collections.Generic.List[string]]::new()
function Read-Members([string]$file, [string[]]$selections, [bool]$projected) {
    $path = Join-Path $inputs $file
    $text = [IO.File]::ReadAllText($path)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    $root = $tree.GetRoot()
    foreach ($selection in $selections) {
        $name = $selection.TrimStart('?')
        $nodes = @($root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and
            $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and
            (($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
                ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                    $_.Declaration.Variables.Identifier.ValueText -ccontains $name))
        })
        if ($selection.StartsWith('?') -and $nodes.Count -eq 0) { continue }
        if ($nodes.Count -ne 1) { throw "Source member contract is not unique: $file $name" }
        $node = $nodes[0]
        if ($projected) { $declarations.Add($text.Substring($node.FullSpan.Start, $node.FullSpan.Length)) }
        $expected.Add([ordered]@{
            source=$path;sha256=(Get-FileHash -LiteralPath $path).Hash;member=$name
            start=$node.FullSpan.Start;length=$node.FullSpan.Length
            firstLine=$tree.GetLineSpan($node.Span).StartLinePosition.Line + 1
        })
    }
}
foreach ($file in ($members.Keys | Sort-Object)) { Read-Members $file $members[$file] $true }
$projectionCount = $expected.Count
$prefix = "using System;`nusing System.Collections.Generic;`nusing System.Text;`nusing UnityEngine;`n"
$prefix += "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n"
$generated = $prefix + ($declarations -join "`n") + "`n} }`n"
$data = Get-Content -LiteralPath $Manifest -Raw | ConvertFrom-Json
if (-not [string]::Equals([IO.File]::ReadAllText($generatedPath), $generated, [StringComparison]::Ordinal)) {
    throw 'Generated code differs from complete recovery completion source projection.'
}
if ($data.members.Count -ne $projectionCount) { throw 'Source span manifest member count differs.' }
for ($i = 0; $i -lt $projectionCount; $i++) {
    foreach ($property in @('source','sha256','member','start','length','firstLine')) {
        if ($data.members[$i].$property -cne $expected[$i][$property]) {
            throw "Source span manifest differs: $i $property"
        }
    }
}
$generatedIdentity = Identity $generatedPath
if ($data.output.path -cne $generatedIdentity.path -or $data.output.sha256 -cne $generatedIdentity.sha256) {
    throw 'Generated source identity differs.'
}
$extractor = Identity (Join-Path $project 'tools/extract_product_members.ps1')
if ($data.extractor.path -cne $extractor.path -or $data.extractor.sha256 -cne $extractor.sha256 -or
    (Get-FileHash -LiteralPath (Join-Path $inputs 'extract_product_members.ps1')).Hash -cne $extractor.sha256) {
    throw 'Source extractor identity differs.'
}
if ($data.parser.Count -ne $parser.Count) { throw 'Source parser input count differs.' }
foreach ($entry in $parser) {
    $actual = @($data.parser | Where-Object { $_.path -ceq $entry.path })
    if ($actual.Count -ne 1 -or $actual[0].sha256 -cne $entry.sha256) {
        throw "Source parser identity differs: $($entry.path)"
    }
}
$completion = 'EtgMultiplayerRecoveryCompletion.cs'
if (Test-Path -LiteralPath (Join-Path $inputs $completion)) {
    Read-Members $completion @('ClientRecoveryCompletionCapacity', 'clientRecoveryCompletions',
        'clientRecoveryCompletionActive', 'ClientRecoveryCompletion', 'CopyRecoveryLife', 'RecoveryLifeSame',
        'RecoveryCompletionObjectCurrent', 'CaptureClientRecoveryCompletion', 'RequireClientRecoveryCompletion',
        'SetClientRecoveryHealth', 'SetClientRecoveryArmor', 'ApplyClientRecoveryCompletion',
        'PublishClientRecoveryCompletion', 'CompleteClientRecoveryHandshake') $false
}
[ordered]@{
    status='PASS_EXACT_SOURCE_PROJECTION_NOT_NATIVE';contractVersion=1
    projectionMemberCount=$projectionCount;memberCount=$expected.Count
    verifier=(Identity $PSCommandPath);parser=$parser;extractor=$extractor
    manifest=(Identity $Manifest);generated=$generatedIdentity;members=@($expected)
} | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $Out -Encoding utf8NoBOM
Write-Output "RECOVERY_COMPLETION_SOURCE_PROJECTION members=$($expected.Count) out=$Out"
