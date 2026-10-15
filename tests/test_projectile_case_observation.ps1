#requires -Version 7.0
# Independent offline regression for the projectile-case observation members: they are
# extracted verbatim from tests/RealPlayProjectileCases.cs and
# tests/RealPlayProjectileCaseDiagnostics.cs, and the real Harmony library installs the real
# prefix/finalizer pair on fixture members. No Unity frame, game run or native execution
# happens here.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('all')][string]$Case = 'all'
)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$Out = [IO.Path]::GetFullPath($Out)
if (-not $Out.StartsWith((Join-Path $project 'build') + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Output must be a fresh build child.'
}
if (Test-Path -LiteralPath $Out) { throw 'Output already exists.' }
$ancestor = [IO.DirectoryInfo]::new($Out)
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Reparse output ancestor.'
    }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $Out
# FileInfo.Parent is null and PSIsContainer stays empty on a raw .NET DirectoryInfo
# (only provider items fill it), so the walk uses a type test: a file continues at its
# Directory, a directory at its Parent, up to the drive root. Reads only.
function Test-NoReparseChain([string]$Path) {
    $item = Get-Item -LiteralPath $Path -Force
    while ($null -ne $item) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { return $false }
        if ($item -is [IO.DirectoryInfo]) { $item = $item.Parent } else { $item = $item.Directory }
    }
    return $true
}

# Byte totals count only direct files of the two verified roots: no recursion, so an
# unknown subdirectory is never entered; subdirectories are reported as the boundary.
function Get-DirectFileBytes([string]$Root) {
    if (-not (Test-Path -LiteralPath $Root)) { return [long]0 }
    return [long]((Get-ChildItem -LiteralPath $Root -File -Force | Measure-Object Length -Sum).Sum)
}
$casesFile = Join-Path $PSScriptRoot 'RealPlayProjectileCases.cs'
$diagnosticsFile = Join-Path $PSScriptRoot 'RealPlayProjectileCaseDiagnostics.cs'
$fixture = Join-Path $PSScriptRoot 'ProjectileCaseObservationTests.cs'
$game = Split-Path $project -Parent
$core = Join-Path $game 'BepInEx/core'
$libraries = @(foreach ($name in @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll')) {
    Join-Path $core $name
})
$parserRoot = Join-Path $project 'tools/sync_audit/bin/Debug/net8.0'
$parsers = @(foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Join-Path $parserRoot $name
})
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
foreach ($path in @($csc) + $libraries + $parsers) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Required offline input is missing: $path"
    }
}
# The fixture runs every case; a suite that silently skipped cases must not read as a pass.
$expectedCases = 11
$scratch = Join-Path $Out 'scratch'
$paths = @($casesFile, $diagnosticsFile, $fixture, $PSCommandPath, $csc) + $libraries + $parsers
$inputs = @($paths | ForEach-Object {
    [ordered]@{path=$_;bytes=(Get-Item -LiteralPath $_).Length;sha256=(Get-FileHash -LiteralPath $_).Hash}
})
$inputs | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'inputs.json') -Encoding utf8NoBOM
$result = [ordered]@{
    status='INCOMPLETE';case=$Case;expectedCases=$expectedCases;cases=0;checks=0
    fixtureChecks=0;fixtureFailures=0;failures=@();summary=@();scratchArtifacts=@()
    harmonyExecution=$false;unityExecution=$false;nativeExecution=$false
    boundary='The observed probe members are extracted verbatim and the real Harmony library installs the patches, but the patched members, the probe host, Unity time/JSON and the native bullet bank are fixtures. No Unity frame, game run or native execution: this proves the emitted frame/heap table schemas, nesting, cross-frame, exception, observer-failure, capacity, phase and allocation-off behaviour only.'
    powerShell=$PSVersionTable.PSVersion.ToString();compilerExit=$null;testExit=$null
}
try {
    foreach ($path in $parsers) { Add-Type -Path $path }
    $spans = [Collections.Generic.List[object]]::new()
    $generated = [Text.StringBuilder]::new()
    $null = $generated.Append("using System;`nusing System.Collections;`nusing System.Collections.Generic;`n")
    $null = $generated.Append("using System.Diagnostics;`nusing System.Globalization;`nusing System.IO;`n")
    $null = $generated.Append("using System.Reflection;`nusing EtgMultiplayer;`nusing HarmonyLib;`nusing UnityEngine;`n")
    $null = $generated.Append("public sealed partial class RealPlayProbe {`n")
    # A declaration may carry several field names: each name keeps its own audit row, and
    # the declaration itself is emitted once, keyed by source path plus span.
    $emitted = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    function Add-ProbeMembers([string]$source, [string[]]$names) {
        $text = [IO.File]::ReadAllText($source)
        $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
        $hash = (Get-FileHash -LiteralPath $source).Hash
        foreach ($name in $names) {
            $nodes = @($root.DescendantNodes() | Where-Object {
                if ($_.Parent.Identifier.ValueText -ne 'RealPlayProbe') { return $false }
                if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                    return $_.Declaration.Variables.Identifier.ValueText -contains $name
                }
                return $_.Identifier.ValueText -ceq $name
            })
            if ($nodes.Count -ne 1) {
                throw "Expected exactly one RealPlayProbe member named '$name' in $source (found $($nodes.Count))."
            }
            $node = $nodes[0]
            $key = '{0}|{1}|{2}' -f $source, $node.Span.Start, $node.Span.Length
            $emit = $emitted.Add($key)
            $spans.Add([ordered]@{source=$source;sha256=$hash;member=$name;kind=$node.Kind().ToString()
                start=$node.Span.Start;length=$node.Span.Length;declarationKey=$key;emitted=$emit
                sourceLine=$node.GetLocation().GetLineSpan().StartLinePosition.Line + 1})
            if ($emit) {
                $null = $generated.Append($text.Substring($node.Span.Start, $node.Span.Length)).Append("`n")
            }
        }
    }
    Add-ProbeMembers $casesFile @('ProjectileCaseFrame', 'ProjectileCaseEvidence', 'projectileCaseName',
        'projectileCaseFrames', 'projectileCaseMap', 'projectileCasePreviousTick', 'projectileCasePhase',
        'projectileCaseCreated', 'projectileCaseFrameDrops', 'projectileCaseStarted', 'ProjectileCaseMode',
        'ObserveProjectileCaseFrame', 'ProjectileCasePercentile', 'WriteProjectileCaseEvidence')
    Add-ProbeMembers $diagnosticsFile @('CaseEventNames', 'CaseEvent', 'CaseHeapScope', 'CaseHeapSample',
        'caseEventMask', 'caseEvents', 'caseHeapSamples', 'caseHeapMethods', 'caseHeapNames', 'caseObjectIds',
        'caseStateProjectile', 'caseHeapEnabled', 'caseIdentityCapacity', 'caseEventDrops', 'caseHeapDrops',
        'caseHeapNesting',
        'InstallProjectileCaseDiagnostics', 'ObserveCaseHeapMethod', 'PrepareProjectileCaseDiagnostics',
        'CaseDiagnosticsActive', 'RecordCaseEvent', 'RecordCaseCreated', 'RecordCasePacket', 'CaseSnapshotSent',
        'CaseSnapshotReceived', 'CaseReplicaCreated', 'CaseNativeDestruction', 'CaseScriptVanish', 'CaseRemoteRemove',
        'CaseHeapBefore', 'CaseHeapFinally', 'RecordCaseHeapSample', 'WriteProjectileCaseDiagnostics')
    $null = $generated.Append("}`n")
    $generatedPath = Join-Path $Out 'ProjectileCaseObservationMembers.cs'
    [IO.File]::WriteAllText($generatedPath, $generated.ToString(), [Text.UTF8Encoding]::new($false))
    $spans | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
    $exe = Join-Path $Out 'projectile-case-observation.exe'
    $arguments = @('/nologo', '/utf8output', '/warn:0', '/langversion:5', '/optimize+', '/target:exe',
        '/main:RealPlayProbe', "/out:$exe") +
        @($libraries | ForEach-Object { "/r:$_" }) + @($generatedPath, $fixture)
    $result.compileCommand = @($csc) + $arguments
    & $csc @arguments 2>&1 | Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    $result.compilerExit = $LASTEXITCODE
    if ($result.compilerExit -ne 0) { throw "Compile failed: $Out\compile.log" }
    & $exe $core $scratch $Case 2>&1 | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $result.testExit = $LASTEXITCODE
    $lines = @(Get-Content -LiteralPath (Join-Path $Out 'test.log'))
    $result.checks = @($lines | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($lines | Where-Object { $_ -match '^FAIL ' })
    $result.summary = @($lines | Where-Object { $_ -match '^PROJECTILE_CASE_OBSERVATION ' })
    $parsed = $null
    if ($result.summary.Count -eq 1) {
        $match = [regex]::Match($result.summary[0],
            '^PROJECTILE_CASE_OBSERVATION cases=(\d+) checks=(\d+) failures=(\d+) harmony=1 unity=0 native=false case=(\S+)$')
        if ($match.Success) {
            $parsed = @{cases=[int]$match.Groups[1].Value;checks=[int]$match.Groups[2].Value
                failures=[int]$match.Groups[3].Value;runCase=$match.Groups[4].Value}
        }
    }
    foreach ($input in $inputs) {
        if ((Get-FileHash -LiteralPath $input.path).Hash -cne $input.sha256) { throw 'Input changed during test.' }
    }
    $result.generatedSha256 = (Get-FileHash -LiteralPath $generatedPath).Hash
    $result.executableSha256 = (Get-FileHash -LiteralPath $exe).Hash
    if ($null -eq $parsed) { throw 'The fixture printed no single parseable summary line.' }
    $result.cases = $parsed.cases
    $result.fixtureChecks = $parsed.checks
    $result.fixtureFailures = $parsed.failures
    $result.runCase = $parsed.runCase
    $result.harmonyExecution = $parsed.cases -gt 0
    if ($parsed.failures -ne 0 -or $result.failures.Count -ne 0 -or $result.testExit -ne 0) {
        $result.status = 'FAIL_PRODUCT_PATH'
        throw 'The observation fixture reported failures.'
    }
    if ($parsed.cases -ne $expectedCases -or $parsed.checks -lt $expectedCases) {
        $result.status = 'FAIL_VACUOUS_SUITE'
        throw "The fixture ran $($parsed.cases) case(s) and $($parsed.checks) assertion(s); a complete suite is required."
    }
    $result.status = 'PASS_OFFLINE'
}
catch {
    if ($result.status -ceq 'INCOMPLETE') { $result.status = 'FAIL_EXECUTION_OR_VALIDATION' }
    $result.error = $_.Exception.Message
    throw
}
finally {
    $cleanup = [ordered]@{
        status='NOT_ATTEMPTED';beforeBytes=0L;afterBytes=0L;scratchDirRetained=$null
        outTargets=@('ProjectileCaseObservationMembers.cs', 'projectile-case-observation.exe')
        scratchTargets=@('projectile-case-events.tsv', 'projectile-case-heap.tsv',
            'projectile-case-frames.tsv', 'projectile-case.json')
        removed=@();notRemoved=@();scratchUnexpected=@();scratchMissing=@()
        incompleteReasons=@();subdirectories=@()
        retained='Input identities, extraction spans, compile and bounded test logs and this receipt.'
    }
    try {
        $live = @(Get-Process | Where-Object {
            $_.Path -and $_.Path.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase)
        })
        if ($live.Count) { throw 'Observation fixture output is still in use.' }
        if (-not (Test-NoReparseChain $Out)) { throw 'Output path has a reparse ancestor.' }
        $cleanup.subdirectories = @(Get-ChildItem -LiteralPath $Out -Directory -Force |
            ForEach-Object { $_.Name })
        $cleanup.beforeBytes = (Get-DirectFileBytes $Out) + (Get-DirectFileBytes $scratch)
        $targets = @()
        foreach ($name in $cleanup.outTargets) {
            $targets += [pscustomobject]@{path=(Join-Path $Out $name);scope=$Out}
        }
        if (Test-Path -LiteralPath $scratch) {
            if (-not (Test-NoReparseChain $scratch)) { throw 'Scratch path has a reparse ancestor.' }
            $present = @(Get-ChildItem -LiteralPath $scratch -Force | ForEach-Object { $_.Name })
            $cleanup.scratchUnexpected = @($present | Where-Object { $cleanup.scratchTargets -notcontains $_ })
            $cleanup.scratchMissing = @($cleanup.scratchTargets | Where-Object { $present -notcontains $_ })
            foreach ($name in $cleanup.scratchTargets) {
                $targets += [pscustomobject]@{path=(Join-Path $scratch $name);scope=$scratch}
            }
        } else { $cleanup.scratchMissing = @($cleanup.scratchTargets) }
        # One pass, one attempt: the first blocked target stops the rest and is recorded,
        # unknown or missing entries are never deleted, and nothing is removed recursively.
        foreach ($target in $targets) {
            $path = $target.path
            if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { continue }
            try {
                $full = [IO.Path]::GetFullPath($path)
                $scope = [IO.Path]::GetFullPath($target.scope)
                if (-not $full.StartsWith($scope + [IO.Path]::DirectorySeparatorChar,
                    [StringComparison]::OrdinalIgnoreCase)) { throw "Outside its declared scope: $full" }
                $file = Get-Item -LiteralPath $path -Force
                if ($file.DirectoryName -ine $scope) { throw "Not directly inside its scope: $full" }
                if (-not (Test-NoReparseChain $path)) {
                    throw "Reparse point in the target's ancestor chain: $full"
                }
                $row = [ordered]@{name=$file.Name;scope=$scope;bytes=$file.Length
                    sha256=(Get-FileHash -LiteralPath $path).Hash}
                Remove-Item -LiteralPath $path -ErrorAction Stop
                $cleanup.removed += $row
            }
            catch {
                $cleanup.notRemoved += [ordered]@{path=$path;reason=$_.Exception.Message}
                $cleanup.status = 'BLOCKED'
                $cleanup.error = $_.Exception.Message
                break
            }
        }
        if ($cleanup.status -ceq 'NOT_ATTEMPTED') {
            # Anything short of all six names removed with no unknown entry left is
            # reported as INCOMPLETE, never as a full cleanup.
            $reasons = @()
            if ($cleanup.removed.Count -ne 6) {
                $reasons += "removed $($cleanup.removed.Count) of 6 explicit targets"
            }
            if ($cleanup.scratchUnexpected.Count -gt 0) {
                $reasons += "unknown scratch entries kept: $($cleanup.scratchUnexpected -join ',')"
            }
            $cleanup.incompleteReasons = $reasons
            $cleanup.status = if ($reasons.Count -eq 0) { 'CLEANED' } else { 'INCOMPLETE' }
        }
        # The scratch directory itself is not a deletion target: only its four named
        # artifacts are, so its retention is recorded instead of a recursive removal.
        $cleanup.scratchDirRetained = Test-Path -LiteralPath $scratch
    }
    catch {
        $cleanup.status = 'BLOCKED'
        $cleanup.error = $_.Exception.Message
    }
    $cleanup.afterBytes = (Get-DirectFileBytes $Out) + (Get-DirectFileBytes $scratch)
    $result.scratchArtifacts = $cleanup.removed
    $result.cleanup = $cleanup
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    $result | ConvertTo-Json -Depth 6
}
