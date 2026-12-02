#requires -Version 7.0
param(
    [string]$Source = '',
    [string]$Out,
    [string]$BaselineRevision = '9bcf6f20'
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $Source) { $Source = Join-Path $project 'src' }
$Source = (Resolve-Path -LiteralPath $Source).Path
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$Out = if ($Out) { [IO.Path]::GetFullPath($Out).TrimEnd('\') } else {
    Join-Path $tempRoot ('etgm-reflection-budget-' + [Guid]::NewGuid().ToString('N'))
}
if ((Split-Path -Parent $Out) -ine $tempRoot -or (Test-Path -LiteralPath $Out)) {
    throw 'Output must be a fresh direct TEMP child.'
}
$ancestor = Get-Item -LiteralPath $tempRoot
while ($null -ne $ancestor) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse output ancestor.' }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $Out
$outputOwner = (Get-Acl -LiteralPath $Out).Owner
$generatedFiles = [Collections.Generic.List[string]]::new()
$completeNames = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs',
    'EtgMultiplayerTransport.cs', 'EtgMultiplayerTransportPolicy.cs', 'EtgMultiplayerProjectileReflectionHandoff.cs',
    'EtgMultiplayerProjectileReflectionState.cs', 'EtgMultiplayerProjectileReflectionReplicaState.cs',
    'EtgMultiplayerProjectileReflectionObservation.cs', 'EtgMultiplayerProjectileReflectionDelivery.cs',
    'EtgMultiplayerProjectileReflectionMessages.cs', 'EtgMultiplayerProjectileReflectionTransportWire.cs',
    'EtgMultiplayerProjectileReflectionTransport.cs')
$memberNames = @('EtgMultiplayerWorld.cs', 'EtgMultiplayerMod.cs',
    'EtgMultiplayerProjectiles.cs', 'EtgMultiplayerSession.cs')
$fixture = Join-Path $PSScriptRoot 'ProjectileReflectionTransportTests.cs'
$projection = Join-Path $PSScriptRoot 'ReflectionWorldProjection.ps1'
. $projection
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$expectedFailures = @(
    'FAIL transport-grant-exception-restores-root-tick: A completed root tick did not retain an empty budget container.',
    'FAIL transport-tick-budget-container-reused: Root ticks did not reuse and clear the same budget container.',
    'FAIL transport-ready-idle-allocation: Ready idle reflection tick allocates.',
    'FAIL transport-tick-budget-container-reused-after-exception: Root ticks did not reuse and clear the same budget container.')
$result = [ordered]@{
    issue=1042;status='INCOMPLETE';source=$Source;sourceHead=$null;out=$Out;baseline=$BaselineRevision;runs=@()
    nativeUnityExecution=$false;nativeReflectionExecution=$false;networkExecution=$false
    parentDispatcherExecution=$false
    compilation='Complete reflection and protocol files plus verbatim World envelope/game-send members; ranged revisions also project the actual reflection range case'
    boundary='Unity clock, Peer/identity tables, recovery predicates, replica publication/application, lease lookup business callbacks and physical sender are explicit fixtures; parent dispatchers have AST wiring checks, not runtime execution'
}
function Read-Product([string]$Name, [string]$Revision) {
    if (-not $Revision) { return [IO.File]::ReadAllText((Join-Path $Source $Name)) }
    $lines = git -C $project show "${Revision}:src/$Name"
    if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline src/$Name" }
    return $lines -join "`n"
}
function Find-Member([string]$File, [string]$Name, [string]$Kind = 'method') {
    $nodes = @($parsed[$File].root.DescendantNodes() | Where-Object {
        $candidate = $_
        if ($candidate.Parent.Identifier.ValueText -ne 'EtgMultiplayerPlugin') { return $false }
        if ($Kind -eq 'method') {
            $candidate -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $candidate.Identifier.ValueText -eq $Name
        } else {
            $candidate -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $candidate.Declaration.Variables.Identifier.ValueText -contains $Name
        }
    })
    if ($nodes.Count -ne 1) { throw "Expected one member: $File $Name ($($nodes.Count))" }
    return $nodes[0]
}
function Append-Member([string]$File, [string]$Name, [string]$Kind = 'method', $Node = $null) {
    if ($null -eq $Node) { $Node = Find-Member $File $Name $Kind }
    $inputFile = $parsed[$File]
    $spans.Add([ordered]@{source=$inputFile.path;member=$Name;kind=$Kind
        sourceLine=$node.GetLocation().GetLineSpan().StartLinePosition.Line+1})
    $null = $generated.Append($inputFile.text.Substring($node.Span.Start, $node.Span.Length)).Append("`n")
}
function Has-MessageReference($Node) {
    return @($Node.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and
        $_.Expression.ToString() -eq 'ProjectileReflectionTransportWire' -and $_.Name.Identifier.ValueText -eq 'Message'
    }).Count -gt 0
}
function Assert-Call([string]$File, [string]$Method, [string]$Call, [bool]$MessageCondition) {
    $node = Find-Member $File $Method
    $calls = @($node.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -eq $Call
    })
    if ($calls.Count -ne 1) { throw "Expected one wiring call: $File $Method -> $Call" }
    if ($MessageCondition) {
        $conditions = @($calls[0].Ancestors() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and (Has-MessageReference $_.Condition)
        })
        if ($conditions.Count -ne 1) { throw "Missing reflection message condition: $Method" }
    }
    $wiring.Add([ordered]@{file=$parsed[$File].path;method=$Method;call=$Call
        sourceLine=$calls[0].GetLocation().GetLineSpan().StartLinePosition.Line+1
        verification='AST call-site only; parent method not executed by this fixture'})
}
try {
    $result.sourceHead = git -C $Source rev-parse HEAD
    foreach ($name in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
        Add-Type -Path (Join-Path $PSHOME "$name.dll")
    }
    $baselineCommit = git -C $project rev-parse --verify "${BaselineRevision}^{commit}"
    if ($LASTEXITCODE -ne 0) { throw 'Baseline must name an existing commit.' }
    $result.baseline = $baselineCommit
    foreach ($control in @('current', 'baseline')) {
        $revision = if ($control -eq 'baseline') { $baselineCommit } else { '' }
        $entry = [ordered]@{control=$control;status='INCOMPLETE';compilerExit=$null;testExit=$null
            checks=0;wiringChecks=0;failures=@();worldEnvelopeExecution=$false;fixtureTransportExecution=$false}
        $result.runs += $entry
        $complete = [Collections.Generic.List[string]]::new()
        foreach ($name in $completeNames) {
            if ($revision) {
                $path = Join-Path $Out "$control-$name"
                $generatedFiles.Add($path)
                [IO.File]::WriteAllText($path, (Read-Product $name $revision), [Text.UTF8Encoding]::new($false))
            } else { $path = Join-Path $Source $name }
            $complete.Add($path)
        }
        $parsed = @{}
        $rangeName = 'EtgMultiplayerPacketValidation.cs'
        $ranged = if (!$revision) { Test-Path -LiteralPath (Join-Path $Source $rangeName) -PathType Leaf } else {
            git -C $project cat-file -e "${revision}:src/$rangeName" 2>$null
            $LASTEXITCODE -eq 0
        }
        $membersForControl = $memberNames
        if ($ranged) {
            $membersForControl += $rangeName
            $coalesceName = 'EtgMultiplayerStateCoalesce.cs'
            if ($revision) {
                $coalescePath = Join-Path $Out "$control-$coalesceName"
                $generatedFiles.Add($coalescePath)
                [IO.File]::WriteAllText($coalescePath, (Read-Product $coalesceName $revision))
            } else { $coalescePath = Join-Path $Source $coalesceName }
            $complete.Add($coalescePath)
            $complete.Add((Join-Path $PSScriptRoot 'ReflectionWorldRangeFixture.cs'))
        }
        foreach ($name in $membersForControl) {
            $text = Read-Product $name $revision
            $parsed[$name] = @{
                path=if ($revision) { "${revision}:src/$name" } else { Join-Path $Source $name }
                text=$text;root=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
            }
        }
        $generated = [Text.StringBuilder]::new()
        $null = $generated.Append("using System; using UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n")
        $spans = [Collections.Generic.List[object]]::new()
        $roots = @{}
        foreach ($name in $parsed.Keys) { $roots[$name] = $parsed[$name].root }
        foreach ($member in (Get-ReflectionWorldProjection $roots)) {
            Append-Member $member.File $member.Node.Identifier.ValueText -Node $member.Node
        }
        if ($ranged) {
            $null = $generated.Append((Get-ReflectionPacketShapeProjection $roots[$rangeName] $roots['EtgMultiplayerWorld.cs'])).Append("`n")
        }
        foreach ($name in @('MaxPeers', 'MsgPlayerState', 'MsgEnemyRemove')) {
            Append-Member 'EtgMultiplayerMod.cs' $name 'field'
        }
        Append-Member 'EtgMultiplayerSession.cs' 'PeerTimeout' 'field'
        $null = $generated.Append("} }`n")
        $generatedPath = Join-Path $Out "$control-ReflectionTransportWorldMembers.cs"
        $generatedFiles.Add($generatedPath)
        [IO.File]::WriteAllText($generatedPath, $generated.ToString(), [Text.UTF8Encoding]::new($false))
        $spans | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out "$control-spans.json") -Encoding utf8NoBOM
        $wiring = [Collections.Generic.List[object]]::new()
        Assert-Call 'EtgMultiplayerMod.cs' 'Update' 'TickProjectileReflectionTransport' $false
        Assert-Call 'EtgMultiplayerMod.cs' 'HandleWorldPacket' 'HandleProjectileReflectionTransport' $true
        Assert-Call 'EtgMultiplayerWorld.cs' 'HandleClientWorldPacket' 'HandleProjectileReflectionTransport' $true
        Assert-Call 'EtgMultiplayerProjectiles.cs' 'ClearProjectileState' 'ClearProjectileReflectionTransport' $false
        Assert-Call 'EtgMultiplayerMod.cs' 'IsCompletePacket' 'ProjectileReflectionTransportWire.Validate' $false
        foreach ($classification in @(@('EtgMultiplayerWorld.cs', 'IsWorldPayload'), @('EtgMultiplayerMod.cs', 'IsBudgetExemptDatagram'))) {
            $node = Find-Member $classification[0] $classification[1]
            if (-not (Has-MessageReference $node)) { throw "Missing packet classification: $($classification[1])" }
            $wiring.Add([ordered]@{file=$parsed[$classification[0]].path;method=$classification[1]
                verification='AST message classification only; classification method not executed'})
        }
        $wiring | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out "$control-wiring.json") -Encoding utf8NoBOM
        $entry.wiringChecks = $wiring.Count
        $executable = Join-Path $Out "$control-projectile-reflection-transport.exe"
        $generatedFiles.Add($executable)
        $arguments = @('/nologo', '/utf8output', '/warn:0', '/langversion:5', '/target:exe', "/out:$executable") +
            $complete.ToArray() + @($generatedPath, $fixture)
        $entry.compileCommand = @($compiler) + $arguments
        & $compiler @arguments 2>&1 | Set-Content -LiteralPath (Join-Path $Out "$control-compile.log") -Encoding utf8NoBOM
        $entry.compilerExit = $LASTEXITCODE
        if ($entry.compilerExit -ne 0) { throw "$control compile failed; compilation failure is not a behavioral negative control." }
        $lines = @(& $executable 2>&1)
        $entry.testExit = $LASTEXITCODE
        $lines | Set-Content -LiteralPath (Join-Path $Out "$control-test.log") -Encoding utf8NoBOM
        $lines | Write-Output
        $entry.failures = @($lines | Where-Object { $_ -like 'FAIL *' })
        $summary = @($lines | Select-String '^REFLECTION_TRANSPORT_CHECKS=(\d+) FAIL=(\d+) WORLD_ENVELOPE=1 PARENT_DISPATCH=0 UNITY=0 NETWORK=0 NATIVE_REFLECTION=0$')
        if ($summary.Count -ne 1) { throw "$control fixture did not finish." }
        $entry.checks = [int]$summary[0].Matches[0].Groups[1].Value
        $failed = [int]$summary[0].Matches[0].Groups[2].Value
        if ($entry.checks -lt 1 -or $failed -ne $entry.failures.Count -or
            ($entry.testExit -eq 0) -ne ($failed -eq 0) -or $entry.testExit -notin @(0, 1)) {
            throw "$control fixture reported an inconsistent result."
        }
        $entry.worldEnvelopeExecution = $true
        $entry.fixtureTransportExecution = $true
        if ($control -eq 'current') {
            if ($failed -ne 0) { throw 'Current fixture failed.' }
            $entry.status = 'PASS_OFFLINE_WORLD_TRANSPORT_NOT_NATIVE'
        } else {
            if ($entry.failures.Count -ne $expectedFailures.Count -or
                @(Compare-Object $expectedFailures $entry.failures).Count -ne 0 -or
                $entry.checks -ne $result.runs[0].checks) {
                throw 'Baseline must fail only the budget container and idle allocation checks.'
            }
            $entry.status = 'CONFIRMED_BASELINE_COUNTEREXAMPLES'
        }
    }
    $result.status = 'PASS_OFFLINE_CURRENT_AND_BASELINE_NOT_NATIVE'
} catch {
    $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
    $result.error = $_.Exception.Message
    Write-Output $result.error
} finally {
    try {
        $resolvedOutput = (Get-Item -LiteralPath $Out).FullName.TrimEnd('\')
        if ((Split-Path -Parent $resolvedOutput) -ine $tempRoot) { throw 'Cleanup output left direct TEMP scope.' }
        $ancestor = Get-Item -LiteralPath $resolvedOutput
        while ($null -ne $ancestor) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse cleanup ancestor.' }
            $ancestor = $ancestor.Parent
        }
        if ((Get-Acl -LiteralPath $resolvedOutput).Owner -cne $outputOwner) { throw 'Output owner changed.' }
        $active = @(Get-Process | Where-Object { $_.Path -and $_.Path.StartsWith($resolvedOutput + '\', [StringComparison]::OrdinalIgnoreCase) })
        if ($active.Count) { throw 'Generated output has active consumers.' }
        foreach ($path in $generatedFiles) {
            if (-not (Test-Path -LiteralPath $path)) { continue }
            $item = Get-Item -LiteralPath $path
            if ($item.DirectoryName -ine $resolvedOutput -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Get-Acl -LiteralPath $path).Owner -cne $outputOwner) { throw 'Generated output owner or location changed.' }
            Remove-Item -LiteralPath $item.FullName
        }
        $result.cleanup = 'Removed baseline source copies, extracted members and executables; retained logs, spans, wiring and result.'
    } catch {
        $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
        $result.cleanup = $_.Exception.Message
    }
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
}
if ($result.status -ne 'PASS_OFFLINE_CURRENT_AND_BASELINE_NOT_NATIVE') { exit 1 }
