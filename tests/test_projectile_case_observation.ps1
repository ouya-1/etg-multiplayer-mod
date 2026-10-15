#requires -Version 7.0
# Independent offline regression for the projectile-case observation members: they are
# extracted verbatim from tests/RealPlayProjectileCases.cs and
# tests/RealPlayProjectileCaseDiagnostics.cs, and the real Harmony library installs the real
# prefix/finalizer pair on fixture members. No Unity frame, game run or native execution
# happens here. The runner also reads tests/RealPlayProbe.cs, the real probe host, to check
# the real wiring by syntax tree: exactly one sample call, taken from LateUpdate with the
# sampler's own tick/gc0 pair, and every case phase entered through the one real phase entry
# point, so the interval that contains a phase switch cannot silently start being dropped.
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

# Real call wiring, read only and by syntax tree: text search would not tell an extracted
# member from a local reimplementation of it. The interval under test must be the probe
# host's own LateUpdate sample pair, the sampler must be the one declared in the real case
# fixture, and every case phase must be entered through the real phase entry point while no
# other member writes the observation series state: that is what keeps the interval which
# contains a phase switch published instead of dropped.
function Test-ProbeWiring([string]$CasesSource, [string]$HostSource) {
    function Get-RealPlayProbeMethod([Microsoft.CodeAnalysis.SyntaxNode]$Root, [string]$Name) {
        return @($Root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq $Name -and
            $_.Parent.Identifier.ValueText -ceq 'RealPlayProbe'
        })
    }
    function Get-IdentifierCalls([Microsoft.CodeAnalysis.SyntaxNode]$Root, [string]$Name) {
        return @($Root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
            $_.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -and
            $_.Expression.Identifier.ValueText -ceq $Name
        })
    }
    function Get-EnclosingMethodName([Microsoft.CodeAnalysis.SyntaxNode]$Node) {
        $owners = @($Node.Ancestors() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]
        })
        if ($owners.Count -lt 1) { return $null }
        return $owners[0].Identifier.ValueText
    }
    $casesRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        [IO.File]::ReadAllText($CasesSource)).GetRoot()
    $hostRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        [IO.File]::ReadAllText($HostSource)).GetRoot()
    $sampler = Get-RealPlayProbeMethod $casesRoot 'ObserveProjectileCaseFrame'
    if ($sampler.Count -ne 1) {
        throw "Expected exactly one RealPlayProbe.ObserveProjectileCaseFrame declaration (found $($sampler.Count))."
    }
    $parameters = @($sampler[0].ParameterList.Parameters)
    if ($parameters.Count -ne 2 -or $parameters[0].Type.ToString() -cne 'long' -or
        $parameters[1].Type.ToString() -cne 'int') {
        throw 'The sampled interval is no longer closed by a (long tick, int gc0) pair.'
    }
    $calls = Get-IdentifierCalls $hostRoot 'ObserveProjectileCaseFrame'
    if ($calls.Count -ne 1) {
        throw "Expected exactly one ObserveProjectileCaseFrame call site in the probe host (found $($calls.Count))."
    }
    $arguments = @($calls[0].ArgumentList.Arguments)
    if ($arguments.Count -ne 2 -or
        $arguments[0].Expression.ToString() -cne $parameters[0].Identifier.ValueText -or
        $arguments[1].Expression.ToString() -cne $parameters[1].Identifier.ValueText) {
        throw ('The probe host must close the interval with its own sampled ' +
            "$($parameters[0].Identifier.ValueText)/$($parameters[1].Identifier.ValueText) pair.")
    }
    $enclosing = Get-EnclosingMethodName $calls[0]
    if ($enclosing -cne 'LateUpdate') {
        throw "The single sample must be taken from the probe host LateUpdate, not from '$enclosing'."
    }
    $phaseMethod = Get-RealPlayProbeMethod $casesRoot 'BeginProjectileCasePhase'
    if ($phaseMethod.Count -ne 1) {
        throw "Expected exactly one RealPlayProbe.BeginProjectileCasePhase declaration (found $($phaseMethod.Count))."
    }
    $phaseWriters = @('BeginProjectileCasePhase', 'ObserveProjectileCaseFrame')
    $assignments = @($casesRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and
        $_.Left -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]
    })
    $guarded = @('projectileCasePhase', 'projectileCasePreviousTick', 'projectileCasePreviousGc0',
        'projectileCaseHasBaseline', 'projectileCaseIntervalPhase')
    $written = @()
    foreach ($assignment in $assignments) {
        $name = $assignment.Left.Identifier.ValueText
        if ($guarded -notcontains $name) { continue }
        $owner = Get-EnclosingMethodName $assignment
        if ($null -eq $owner) { throw "$name is assigned outside every method." }
        $allowed = if ($name -ceq 'projectileCasePhase') { @('BeginProjectileCasePhase') } else { $phaseWriters }
        if ($allowed -notcontains $owner) {
            throw "$name is assigned in ${owner}: only $($allowed -join ', ') may write the observation series state."
        }
        if ($written -notcontains $name) { $written += $name }
    }
    $missed = @($guarded | Where-Object { $written -notcontains $_ })
    if ($missed.Count -gt 0) {
        throw "The observation series state is not written where it is declared to be: $($missed -join ', ')."
    }
    $driver = Get-RealPlayProbeMethod $casesRoot 'ProjectileCaseChecks'
    if ($driver.Count -ne 1) {
        throw "Expected exactly one RealPlayProbe.ProjectileCaseChecks declaration (found $($driver.Count))."
    }
    $phaseCalls = @($driver[0].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
        $_.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -and
        $_.Expression.Identifier.ValueText -ceq 'BeginProjectileCasePhase'
    })
    if ($phaseCalls.Count -lt 4) {
        throw ('The case driver must enter every phase through BeginProjectileCasePhase ' +
            "(found $($phaseCalls.Count) calls).")
    }
    $phases = @($phaseCalls | ForEach-Object { $_.ArgumentList.Arguments[0].Expression.ToString() })
    foreach ($phase in @('0', '1', '2', '3')) {
        if ($phases -notcontains $phase) {
            throw "The case driver never enters phase $phase through BeginProjectileCasePhase."
        }
    }
    # g164: the driver must enter phase 2 and then wait on the phase-2-ready barrier before it
    # runs any wave, so peer A cannot fire while peer B is still in phase 1. This is checked by
    # source position rather than by text search: the barrier argument must be the handshake's
    # own stage constant, it must appear after the phase-2 entry and before the wave runner call.
    $phase2Calls = @($phaseCalls | Where-Object {
        $_.ArgumentList.Arguments[0].Expression.ToString() -ceq '2'
    })
    if ($phase2Calls.Count -lt 1) { throw 'The case driver never enters phase 2.' }
    $firstPhase2 = ($phase2Calls | Sort-Object { $_.SpanStart } | Select-Object -First 1).SpanStart
    $waveCalls = @($driver[0].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
        $_.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -and
        $_.Expression.Identifier.ValueText -ceq 'RunProjectileCaseWaves'
    })
    if ($waveCalls.Count -ne 1) {
        throw "Expected exactly one RunProjectileCaseWaves call in the case driver (found $($waveCalls.Count))."
    }
    $waveStart = $waveCalls[0].SpanStart
    # The phase2-ready barrier: a Barrier(...) call whose single argument names the handshake
    # stage constant. Matched by identifier so a renamed constant still has to be routed through
    # the handshake type rather than pasted as a bare string.
    $readyBarriers = @($driver[0].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
        $_.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -and
        $_.Expression.Identifier.ValueText -ceq 'Barrier' -and
        $_.ArgumentList.Arguments.Count -eq 1 -and
        $_.ArgumentList.Arguments[0].Expression.ToString() -ceq 'ProjectileCaseHandshake.StagePhase2Ready'
    })
    if ($readyBarriers.Count -ne 1) {
        throw ('The case driver must wait on the ProjectileCaseHandshake.StagePhase2Ready ' +
            "barrier exactly once (found $($readyBarriers.Count)).")
    }
    $readyStart = $readyBarriers[0].SpanStart
    if ($readyStart -le $firstPhase2) {
        throw 'The phase-2-ready handshake must come after the driver enters phase 2, not before.'
    }
    if ($readyStart -ge $waveStart) {
        throw 'The phase-2-ready handshake must gate the wave runner, not follow it.'
    }
    return [ordered]@{sampler='ObserveProjectileCaseFrame'; callSite=$enclosing
        tickArgument=$parameters[0].Identifier.ValueText; gcArgument=$parameters[1].Identifier.ValueText
        phasesEntered=@($phases | Sort-Object -Unique); seriesStateWriters=$phaseWriters
        driverCalls=$phaseCalls.Count
        phase2Handshake='ProjectileCaseHandshake.StagePhase2Ready'
        handshakeAfterPhase2=($readyStart -gt $firstPhase2)
        handshakeBeforeWaves=($readyStart -lt $waveStart)}
}
$casesFile = Join-Path $PSScriptRoot 'RealPlayProjectileCases.cs'
$diagnosticsFile = Join-Path $PSScriptRoot 'RealPlayProjectileCaseDiagnostics.cs'
# g164: the wave planner, the phase-2 handshake and the wave record are real fixture members
# declared in their own file. They are extracted verbatim like the rest, so the offline cases
# below drive the real scheduling code instead of a copy of it.
$waveFile = Join-Path $PSScriptRoot 'ProjectileCaseWave.cs'
$fixture = Join-Path $PSScriptRoot 'ProjectileCaseObservationTests.cs'
$probeHost = Join-Path $PSScriptRoot 'RealPlayProbe.cs'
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
foreach ($path in @($csc, $probeHost) + $libraries + $parsers) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Required offline input is missing: $path"
    }
}
# The fixture runs every case; a suite that silently skipped cases must not read as a pass.
# g166 raised this from 32: the plan-only wave cases were replaced by cases that really execute
# the extracted wave driver and native script clock, so the count grew accordingly.
# g170 raised it to 40: the real A/B call path is covered by one dual-peer case that runs the
# real wave driver for both roles and completes both peers through the real receipt exchange.
$expectedCases = 40
$scratch = Join-Path $Out 'scratch'
$paths = @($casesFile, $diagnosticsFile, $waveFile, $fixture, $probeHost, $PSCommandPath, $csc) + $libraries + $parsers
$inputs = @($paths | ForEach-Object {
    [ordered]@{path=$_;bytes=(Get-Item -LiteralPath $_).Length;sha256=(Get-FileHash -LiteralPath $_).Hash}
})
$inputs | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'inputs.json') -Encoding utf8NoBOM
$result = [ordered]@{
    status='INCOMPLETE';case=$Case;expectedCases=$expectedCases;cases=0;checks=0
    fixtureChecks=0;fixtureFailures=0;failures=@();summary=@();scratchArtifacts=@()
    harmonyExecution=$false;unityExecution=$false;nativeExecution=$false;wiring=$null
    boundary='The observed probe members are extracted verbatim and the real Harmony library installs the patches, but the patched members, the probe host, Unity time/JSON, the native bullet bank, the three low-level native creation entries (SpawnManager.Spawn, PrefabPool.SpawnInstance, PrefabPool.SpawnNew) and the two reflection transport members (TickProjectileReflectionTransport, SendReflectionTransportPacket) are fixtures. The reflection transport stand-ins are explicit test doubles, not a native #17 reflection business acceptance. No Unity frame, game run or native execution: this proves the emitted frame/heap table schemas, the exact-overload installation of the three low-level creation points and the two exact private reflection transport members, their call records (nesting read from the recorded call interval, typed ignoresPools, heapSampled=false with an NA delta instead of a zero allocation, and these low-level and transport rows are call records rather than an overhead, GC-pause or fix measurement), the observer-own pre/post boundaries (prefixTick/finalTick on the same Stopwatch clock, appended after the original 14 columns whose semantics and order are unchanged; they name observer overhead, not thread allocation, not the labelled method cost and not a GC pause), and the nesting, cross-frame, exception, observer-failure, capacity, phase-switch, GC-window and allocation-off behaviour of the observation members only, and it checks the real wiring by syntax tree: the probe host takes its single sample from LateUpdate with the sampler''s own tick/gc0 pair and the real case driver enters every phase through the one real phase entry point.'
    powerShell=$PSVersionTable.PSVersion.ToString();compilerExit=$null;testExit=$null
}
try {
    foreach ($path in $parsers) { Add-Type -Path $path }
    $result.wiring = Test-ProbeWiring -CasesSource $casesFile -HostSource $probeHost
    $spans = [Collections.Generic.List[object]]::new()
    $generated = [Text.StringBuilder]::new()
    $null = $generated.Append("using System;`nusing System.Collections;`nusing System.Collections.Generic;`n")
    $null = $generated.Append("using System.Diagnostics;`nusing System.Globalization;`nusing System.IO;`n")
    $null = $generated.Append("using System.Reflection;`nusing System.Text;`nusing EtgMultiplayer;`nusing HarmonyLib;`nusing UnityEngine;`n")
    # g166: the extracted wave driver and script clock declare Brave.BulletScript and
    # Dungeonator types, exactly as the real sources do, so the generated translation unit
    # carries the same using directives they carry.
    $null = $generated.Append("using Brave.BulletScript;`nusing Dungeonator;`n")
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
        'projectileCaseFrames', 'projectileCaseMap', 'projectileCasePreviousTick', 'projectileCaseHasBaseline',        'projectileCasePreviousGc0', 'projectileCaseIntervalPhase', 'projectileCasePhase',
        'projectileCaseCreated', 'projectileCaseFrameDrops', 'projectileCaseStarted', 'ProjectileCaseMode',
        'waveMode', 'waveHandshake', 'waveLoadComplete', 'waveRecords', 'overlapObserved', 'activePlan',
        'projectileCasePeakConcurrentWaves', 'projectileCasePeakConcurrentBullets',
        'waveClock', 'waveClockType', 'waveFinalTick', 'waveScriptTicksAtEnd', 'waveTicksCoverLifetime',
        'waveScheduleInterrupted', 'waveLoadDrained', 'waveLoadCompleteObserved', 'waveLoadCompleteShared',
        'waveLoadCompletePending', 'waveLoadCompleteFailure',
        'wavePhase2FirstFrame', 'wavePhase2LastFrame', 'waveLoadFirstFrame', 'waveLoadLastFrame',
        'wavePhase2Seconds', 'waveLoadSeconds', 'DrainGraceSeconds', 'waveOwnBullets',
        'LoadCompleteReceiptSeconds',
        'BeginProjectileCasePhase', 'ObserveProjectileCaseFrame', 'ProjectileCasePercentile',
        'ProjectileCaseLiveBulletCount', 'DispatchProjectileCaseWave', 'RunProjectileCaseWaves',
        'WriteProjectileCaseEvidence')
    Add-ProbeMembers $diagnosticsFile @('CaseEventNames', 'CaseEvent', 'CaseHeapScope', 'CaseHeapSample',
        'caseEventMask', 'caseEvents', 'caseHeapSamples', 'caseHeapMethods', 'caseHeapNames', 'caseHeapSampled',
        'caseObjectIds', 'caseStateProjectile', 'caseHeapEnabled', 'caseIdentityCapacity', 'caseEventDrops',
        'caseHeapDrops', 'caseHeapNesting',
        'InstallProjectileCaseDiagnostics', 'ObserveCaseHeapMethod', 'DeclaredMethod',
        'PrepareProjectileCaseDiagnostics',
        'CaseDiagnosticsActive', 'RecordCaseEvent', 'RecordCaseCreated', 'RecordCasePacket', 'CaseSnapshotSent',
        'CaseSnapshotReceived', 'CaseReplicaCreated', 'CaseNativeDestruction', 'CaseScriptVanish', 'CaseRemoteRemove',
        'CaseHeapBefore', 'CaseHeapSpawnBefore', 'CaseHeapFinally', 'RecordCaseHeapSample',
        'WriteProjectileCaseDiagnostics', 'DeclaredNestedType')
    $null = $generated.Append("}`n")
    # g164: the wave planner, the phase-2 handshake and the wave record are top-level types
    # declared in ProjectileCaseWave.cs (not partials of RealPlayProbe), so they are extracted
    # by exact type name. A type that is missing or declared twice fails here instead of
    # silently falling back to the fixture's own model of the schedule.
    function Add-TopLevelTypes([string]$source, [string[]]$names) {
        $text = [IO.File]::ReadAllText($source)
        $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
        $hash = (Get-FileHash -LiteralPath $source).Hash
        foreach ($name in $names) {
            $nodes = @($root.DescendantNodes() | Where-Object {
                $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.CompilationUnitSyntax] -and
                $_.Identifier.ValueText -ceq $name
            })
            if ($nodes.Count -ne 1) {
                throw "Expected exactly one top-level type named '$name' in $source (found $($nodes.Count))."
            }
            $node = $nodes[0]
            $key = '{0}|{1}|{2}' -f $source, $node.Span.Start, $node.Span.Length
            if (-not $emitted.Add($key)) { continue }
            $spans.Add([ordered]@{source=$source;sha256=$hash;member=$name;kind=$node.Kind().ToString()
                start=$node.Span.Start;length=$node.Span.Length;declarationKey=$key;emitted=$true
                sourceLine=$node.GetLocation().GetLineSpan().StartLinePosition.Line + 1})
            $null = $generated.Append($text.Substring($node.Span.Start, $node.Span.Length)).Append("`n")
        }
    }
    Add-TopLevelTypes $waveFile @('ProjectileCaseWavePlan', 'ProjectileCaseScriptClock',
        'ProjectileCaseHandshake', 'ProjectileCaseLoadComplete', 'ProjectileCaseReceiptExchange',
        'ProjectileCaseWaveRecord')
    # g166: the wave driver really creates these bullets, so the authored trajectory type is
    # extracted verbatim too -- a driver test that ran against a stand-in bullet would not be
    # executing the real emission path.
    Add-TopLevelTypes $casesFile @('ProjectileCaseBullet')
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
