#requires -Version 7.0
param([string]$Baseline = 'db9d91da')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
foreach ($library in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$library.dll")
}
function Read-Product($file, [bool]$candidate) {
    $path = "src/EtgMultiplayer$file.cs"
    if ($candidate) { return [IO.File]::ReadAllText((Join-Path $project $path)) }
    $lines = git -C $project show "${Baseline}:$path"
    if ($LASTEXITCODE -ne 0) { throw "Baseline missing: $path" }
    return $lines -join "`n"
}
function Project-Product($name, [bool]$candidate) {
    $source = Read-Product 'PastScene' $candidate
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
    $type = $root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    }
    $names = @('PastSceneSource','PastSceneSend','PublishPastScene','SendPastSceneStates')
    if ($candidate) { $names += @('PublishPastSceneRenderer','pastSceneSendIds') }
    $members = foreach ($memberName in $names) {
        $membersFound = @($type.Members | Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $memberName) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                $_.Declaration.Variables.Identifier.ValueText -ccontains $memberName)
        })
        if ($membersFound.Count -ne 1) { throw "Could not project $memberName" }
        $membersFound[0].ToFullString()
    }
    $fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'PastScene2097PressureTests.cs'))
    $implementation = if ($candidate) {
        'source.CacheMeshSnapshots = true; PublishPastSceneRenderer(source, frame, now);'
    } else {
        'if (source.ShouldPublishSample(frame, now)) PublishPastScene(frame, false);'
    }
    $reapply = if ($candidate) { 'assembler.Accept(packet, true)' } else { 'assembler.Accept(packet)' }
    "namespace $name { $(Read-Product 'PastSceneWire' $candidate) }"
    "namespace $name { $(Read-Product 'Protocol' $candidate) }"
    "namespace $name { $(Read-Product 'ReliableStream' $candidate) }"
    "namespace $name { $($fixture.Replace('SAMPLE_IMPLEMENTATION', $implementation).Replace('REAPPLY_IMPLEMENTATION', $reapply)) }"
    "namespace $name.EtgMultiplayer { using System; using System.Collections.Generic; public partial class EtgMultiplayerPlugin { $($members -join "`n") } }"
}
$sources = @(Project-Product 'PastBaseline' $false) + @(Project-Product 'PastCandidate' $true)
Add-Type -TypeDefinition ($sources -join "`n") -CompilerOptions @('/optimize+','/nowarn:0649')
$old = [PastBaseline.EtgMultiplayer.PastScene2097Pressure]::Run($false)
$new = [PastCandidate.EtgMultiplayer.PastScene2097Pressure]::Run($true)
if ($old.Wire -cne $new.Wire) { throw 'wire255 golden comparison differs' }
for ($mode = 0; $mode -lt 2; $mode++) {
    $label = @('static','low-change')[$mode]
    $prior = $old.Measurements[$mode]; $current = $new.Measurements[$mode]
    "PAST2097 $label packets=$($prior.Packets)->$($current.Packets) encoded_fragments=$($prior.Encoded)->$($current.Encoded) bytes=$($prior.Bytes)->$($current.Bytes)"
    if ($current.Packets -ge $prior.Packets -or $current.Encoded -ge $prior.Encoded -or $current.Bytes -ge $prior.Bytes) { throw "No improvement: $label" }
}
if ($new.DecodeBytes -ge $old.DecodeBytes) { throw 'Varying-size decode allocation did not improve' }
"PAST2097 decode_1200_frames bytes=$($old.DecodeBytes)->$($new.DecodeBytes)"
"PAST2097 wire=$($new.Revision) parity=PASS recovery=$($new.RecoveryChecks) native=false"
