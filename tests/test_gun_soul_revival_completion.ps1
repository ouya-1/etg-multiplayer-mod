#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'revival-early', 'live-saved-mismatch', 'live-wrapper-lost',
        'live-result-skipped', 'result-repeated')][string]$NegativeControl = 'none'
)

$ErrorActionPreference = 'Stop'
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\', '/')
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\', '/')
if ([IO.Path]::GetDirectoryName($output) -ine $tempRoot) { throw 'OutputDirectory must be a direct TEMP child.' }
if (Test-Path -LiteralPath $output) { throw 'OutputDirectory must be new; existing results are retained.' }

function Assert-NoReparse([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse ancestor: $cursor"
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}

$recoverySource = Join-Path $sourceRoot 'src/EtgMultiplayerGunSoulRecovery.cs'
$worldSource = Join-Path $sourceRoot 'src/EtgMultiplayerGunSoulWorldRecovery.cs'
$scopedSource = Join-Path $sourceRoot 'src/EtgMultiplayerScopedNativeIterator.cs'
$resetSource = Join-Path $sourceRoot 'src/EtgMultiplayerGunSoulReset.cs'
$roomSource = Join-Path $sourceRoot 'src/EtgMultiplayerGunSoulWorld.cs'
$wireSource = Join-Path $sourceRoot 'src/EtgMultiplayerGunSoulResetWire.cs'
$fixtureSource = Join-Path $PSScriptRoot 'GunSoulRevivalCompletionTests.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
foreach ($path in @($recoverySource, $worldSource, $scopedSource, $resetSource, $roomSource, $wireSource, $fixtureSource, $compiler)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing input: $path" }
}
Assert-NoReparse $output
$sourceHead = & git -C $sourceRoot rev-parse HEAD
if ($LASTEXITCODE -ne 0) { throw 'Cannot read SourceDirectory Git HEAD.' }
$selectedSourcePaths = @('src/EtgMultiplayerGunSoulRecovery.cs',
    'src/EtgMultiplayerGunSoulWorldRecovery.cs', 'src/EtgMultiplayerScopedNativeIterator.cs',
    'src/EtgMultiplayerGunSoulReset.cs', 'src/EtgMultiplayerGunSoulWorld.cs', 'src/EtgMultiplayerGunSoulResetWire.cs')
$sourceChanges = @(& git -C $sourceRoot diff HEAD --name-only -- $selectedSourcePaths)
if ($LASTEXITCODE -ne 0) { throw 'Cannot read selected product differences.' }

$legacyCases = @('staged-completion', 'resurrection-exception', 'landing-exception',
    'player-retired-resurrection', 'player-retired-landing', 'epoch-retired-resurrection',
    'epoch-retired-landing', 'clear-resurrection', 'clear-landing', 'saved-sequence-equal', 'saved-sequence-newer')
$expectedCases = $legacyCases + @('live-phase1-yield-handoff', 'live-phase1-sync-handoff', 'live-landing-handoff',
    'live-landing-complete-handoff', 'live-landing-failure-handoff', 'live-world-interrupted')
$negativeFailures = @{
    'revival-early' = 'FAIL staged-completion :: landing yield cannot commit'
    'live-saved-mismatch' = 'FAIL live-phase1-yield-handoff :: live handoff must not repeat Continue or FullHeal'
    'live-wrapper-lost' = 'FAIL live-landing-handoff :: live landing handoff must not start a second native action'
    'live-result-skipped' = 'FAIL live-landing-handoff :: live landing handoff restores rolled back position cap hollow armor and camera'
    'result-repeated' = 'FAIL live-landing-handoff :: pending handoff does not reinitialize or reinstall the recovery result'
}
$expectedFailure = $negativeFailures[$NegativeControl]
$scratch = [Collections.Generic.List[string]]::new()
$processes = [Collections.Generic.List[Diagnostics.Process]]::new()
$result = [ordered]@{
    status = 'NOT_RUN'; issues = @(1117, 1118); sourceDirectory = $sourceRoot; sourceHead = $sourceHead
    sourceMode = 'WORKTREE_FILES'; selectedSourceChanges = $sourceChanges; fixture = $fixtureSource
    negativeControl = $NegativeControl; expectedFailure = $expectedFailure; mutations = 0
    compileExit = $null; testExit = $null; runnerExit = 2; cases = 0; checks = 0
    legacyChecks = 0; caseResults = @(); failures = @(); errors = @(); extracted = @(); cleanup = 'NOT_RUN'
    nativeUnityExecution = $false; harmonyExecution = $false; window = 'NOT_USED'
    boundaries = @(
        'Twelve complete product members are extracted with PSHOME Roslyn; ScopedNativeIterator.cs and GunSoulResetWire.cs are compiled unchanged.'
        'Continue is a native endpoint stand-in: it calls the real resurrection postfix before scheduling the returned wrapper.'
        'Legacy cases retain one controlled resurrection yield. New live cases also exercise synchronous resurrection matching Continue(isChest=true, clip=null); live-phase1-yield is a controlled stress boundary.'
        'Landing yields once, then exhausts or throws. A deterministic scheduler invokes actual wrapper MoveNext and Dispose.'
        'FullHeal counts the outer Continue endpoint call only; CoopResurrectInternal also heals in the game and is not implemented here.'
        'The native world endpoint yields, then dispatches actual GunSoulResetFallSpawn; actual RunGunSoulWorld owns its completion and disposal.'
        'Unity objects, room lookup, camera, protection, native presentation and FullHeal effects are endpoint stand-ins, not game execution.'
        'GunSoulRecovery is a minimal input-data stand-in; this suite does not exercise journal codecs or private piles.'
        'A transparent fixture sequence property counts writes by the real Commit method; it replaces field storage only and runs no callback.'
        'Retirement cases resume the stale wrapper and clear it; they do not prohibit a later new recovery attempt.'
        'Live plan input enters real PrepareGunSoulPlayer; Begin and helper handoff are real. No frame routing, normal Finish timing, online Tick/F1, world history, handshake or hostResume coverage is claimed.'
    )
}
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$exitCode = 2
Write-Output "GUNSOUL_REVIVAL_OUTPUT=$output"

function Invoke-Child([string]$Executable, [string[]]$Arguments, [string]$LogName) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $Executable
    $start.WorkingDirectory = $output
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $child = [Diagnostics.Process]::new()
    $child.StartInfo = $start
    if (-not $child.Start()) { throw "Child did not start: $Executable" }
    $processes.Add($child)
    $stdout = $child.StandardOutput.ReadToEndAsync()
    $stderr = $child.StandardError.ReadToEndAsync()
    $timedOut = -not $child.WaitForExit(30000)
    if ($timedOut) { $child.Kill($true); $child.WaitForExit() }
    $text = $stdout.GetAwaiter().GetResult()
    $errorText = $stderr.GetAwaiter().GetResult()
    [IO.File]::WriteAllText((Join-Path $output "$LogName.log"), $text, [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText((Join-Path $output "$LogName.err.log"), $errorText, [Text.UTF8Encoding]::new($false))
    if ($timedOut) { throw "Child timeout: $LogName" }
    return [pscustomobject]@{ exitCode = $child.ExitCode; text = $text; stderr = $errorText }
}

function Replace-Once([string]$Text, [string]$Before, [string]$After) {
    if ([regex]::Matches($Text, [regex]::Escape($Before)).Count -ne 1) {
        throw "Product mutation target is missing or ambiguous: $Before"
    }
    return $Text.Replace($Before, $After)
}

try {
    foreach ($library in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $PSHOME $library)
    }
    $parts = [Collections.Generic.List[string]]::new()
    $selections = [ordered]@{
        $recoverySource = @('GunSoulRecoveryRevival', 'GunSoulRecoveryNativeIterator',
            'GunSoulRecoveryRevivalCurrent', 'PrepareGunSoulRecoveryRevival',
            'GunSoulRecoveryResurrectionPostfix', 'ClearGunSoulRecoveryRevival')
        $worldSource = @('CommitGunSoulRecoveryRevival', 'BeginGunSoulWorldRecovery')
        $resetSource = @('GunSoulResetPlan', 'PrepareGunSoulPlayer', 'RunGunSoulWorld')
        $roomSource = @('GunSoulResetFallSpawn')
    }
    foreach ($path in $selections.Keys) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path))
        $parseErrors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
        if ($parseErrors.Count) { throw "Product source parse error: $path" }
        $owners = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
        })
        if ($owners.Count -ne 1) { throw "Product owner is not unique: $path" }
        foreach ($name in $selections[$path]) {
            $members = @($owners[0].Members | Where-Object {
                $_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name
            })
            if ($members.Count -ne 1) { throw "Product member is not unique: $name" }
            $text = $members[0].ToFullString()
            if ($name -eq 'PrepareGunSoulRecoveryRevival') {
                switch ($NegativeControl) {
                    'revival-early' {
                        $text = Replace-Once $text 'if (revival.failed || !revival.landing.completed) return false;' ''
                        $result.mutations++
                    }
                    'live-saved-mismatch' {
                        $text = Replace-Once $text 'revival.saved != null && revival.saved != saved' 'revival.saved != saved'
                        $result.mutations++
                    }
                    'live-result-skipped' {
                        $text = Replace-Once $text 'if (!revival.resultPrepared)' 'if (revival.landing == null)'
                        $result.mutations++
                    }
                    'result-repeated' {
                        $text = Replace-Once $text 'revival.resultPrepared = true;' ''
                        $result.mutations++
                    }
                }
            } elseif ($name -eq 'GunSoulResetFallSpawn' -and $NegativeControl -eq 'live-wrapper-lost') {
                $text = Replace-Once $text 'revival.landing = new GunSoulRecoveryNativeIterator(plugin, revival, native);' ''
                $text = Replace-Once $text 'player.StartCoroutine(revival.landing);' 'player.StartCoroutine(native);'
                $result.mutations++
            }
            $parts.Add($text)
            $result.extracted += @{ file = $path; member = $name;
                line = $tree.GetLineSpan($members[0].Span).StartLinePosition.Line + 1 }
        }
    }
    if ($parts.Count -ne 12 -or $result.mutations -ne [int]($NegativeControl -ne 'none')) {
        throw 'Incomplete extraction or negative control was not applied exactly once.'
    }
    $productPath = Join-Path $output 'ProductMembers.cs'
    $scopedPath = Join-Path $output 'ScopedNativeIterator.cs'
    $wirePath = Join-Path $output 'GunSoulResetWire.cs'
    $fixturePath = Join-Path $output 'GunSoulRevivalCompletionTests.cs'
    $executable = Join-Path $output 'GunSoulRevivalCompletionTests.exe'
    foreach ($path in @($productPath, $scopedPath, $wirePath, $fixturePath, $executable)) { $scratch.Add($path) }
    $imports = 'using System; using System.Collections; using System.Collections.Generic; using System.IO; using Dungeonator; using HarmonyLib; using UnityEngine;'
    [IO.File]::WriteAllText($productPath, $imports + "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
        ($parts -join "`n") + "`n} }", [Text.UTF8Encoding]::new($false))
    Copy-Item -LiteralPath $scopedSource -Destination $scopedPath
    Copy-Item -LiteralPath $wireSource -Destination $wirePath
    Copy-Item -LiteralPath $fixtureSource -Destination $fixturePath
    $framework = Split-Path -Parent $compiler
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5',
        "/reference:$(Join-Path $framework 'System.dll')", "/reference:$(Join-Path $framework 'System.Core.dll')",
        "/out:$executable", $productPath, $scopedPath, $wirePath, $fixturePath)
    $compiled = Invoke-Child $compiler $arguments 'compile'
    $result.compileExit = $compiled.exitCode
    if ($compiled.exitCode -ne 0) { $result.status = 'COMPILE_FAILED'; throw 'Compile failure is not behavior evidence.' }
    $ran = Invoke-Child $executable @() 'test'
    $result.testExit = $ran.exitCode
    Write-Output $ran.text
    $lines = @($ran.text -split '\r?\n' | Where-Object { $_ })
    $result.failures = @($lines | Where-Object { $_.StartsWith('FAIL ') })
    $result.errors = @($lines | Where-Object { $_.StartsWith('ERROR ') })
    $summaries = [regex]::Matches($ran.text, '(?m)^GUNSOUL-REVIVAL cases=(\d+) checks=(\d+) failures=(\d+) errors=(\d+)\r?$')
    if ($summaries.Count -ne 1) { throw 'Missing unique behavior summary.' }
    $result.cases = [int]$summaries[0].Groups[1].Value
    $result.checks = [int]$summaries[0].Groups[2].Value
    $actualCases = @($lines | Where-Object { $_.StartsWith('CASE ') } | ForEach-Object { $_.Substring(5) })
    $differences = @(Compare-Object ($expectedCases | Sort-Object) ($actualCases | Sort-Object))
    if ($result.checks -eq 0 -or $result.cases -ne $expectedCases.Count -or
        $actualCases.Count -ne $expectedCases.Count -or $differences.Count -ne 0 -or
        [int]$summaries[0].Groups[3].Value -ne $result.failures.Count -or
        [int]$summaries[0].Groups[4].Value -ne $result.errors.Count) { throw 'Empty or inconsistent behavior coverage.' }
    $caseResults = [regex]::Matches($ran.text, '(?m)^CASE_RESULT ([a-z0-9-]+) checks=(\d+) failures=(\d+) errors=(\d+)\r?$')
    if ($caseResults.Count -ne $expectedCases.Count) { throw 'Missing per-case coverage results.' }
    $checkSum = 0
    foreach ($name in $expectedCases) {
        $caseMatches = @($caseResults | Where-Object { $_.Groups[1].Value -ceq $name })
        if ($caseMatches.Count -ne 1) { throw "Missing or duplicate case result: $name" }
        $caseChecks = [int]$caseMatches[0].Groups[2].Value
        $caseFailures = @($result.failures | Where-Object { $_.StartsWith("FAIL $name :: ") }).Count
        $caseErrors = @($result.errors | Where-Object { $_.StartsWith("ERROR $name :: ") }).Count
        $passes = @($lines | Where-Object { $_ -ceq "PASS $name" }).Count
        if ($caseChecks -lt 1 -or [int]$caseMatches[0].Groups[3].Value -ne $caseFailures -or
            [int]$caseMatches[0].Groups[4].Value -ne $caseErrors -or $passes -ne [int]($caseFailures + $caseErrors -eq 0)) {
            throw "Empty or inconsistent case: $name"
        }
        $checkSum += $caseChecks
        $result.caseResults += @{ name = $name; checks = $caseChecks; failures = $caseFailures; errors = $caseErrors }
    }
    if ($checkSum -ne $result.checks) { throw 'Summary check count differs from per-case counts.' }
    $legacySummaries = [regex]::Matches($ran.text, '(?m)^GUNSOUL-REVIVAL-LEGACY cases=(\d+) checks=(\d+) failures=(\d+) errors=(\d+)\r?$')
    if ($legacySummaries.Count -ne 1 -or [int]$legacySummaries[0].Groups[1].Value -ne 11) {
        throw 'Missing the eleven original helper scenarios.'
    }
    $result.legacyChecks = [int]$legacySummaries[0].Groups[2].Value
    $legacyResults = @($result.caseResults | Where-Object { $legacyCases -contains $_.name })
    if ($result.legacyChecks -ne ($legacyResults | Measure-Object checks -Sum).Sum -or
        [int]$legacySummaries[0].Groups[3].Value -ne ($legacyResults | Measure-Object failures -Sum).Sum -or
        [int]$legacySummaries[0].Groups[4].Value -ne ($legacyResults | Measure-Object errors -Sum).Sum) {
        throw 'Inconsistent original helper coverage.'
    }
    if ($result.errors.Count -ne 0 -or $ran.stderr.Length -ne 0 -or $ran.exitCode -notin @(0, 1)) {
        throw 'Fixture execution error is not negative-control evidence.'
    }
    if ($NegativeControl -eq 'none') {
        if ($ran.exitCode -ne 0 -or $result.failures.Count -ne 0) {
            $result.status = 'BEHAVIOR_FAILED'; $exitCode = 1
        } elseif ($result.legacyChecks -ne 69 -or $result.checks -lt 120) {
            throw 'Successful baseline requires the original 69 helper checks and at least 120 checks in total.'
        } else { $result.status = 'PASS_SCOPED_CLR'; $exitCode = 0 }
    } elseif ($ran.exitCode -eq 1 -and $result.failures -contains $expectedFailure) {
        $result.status = 'NEGATIVE_CONTROL_CONFIRMED'; $exitCode = 0
    } else { $result.status = 'NEGATIVE_CONTROL_MISSED'; $exitCode = 1 }
} catch {
    $result.error = $_.Exception.Message
    if ($result.status -eq 'NOT_RUN') { $result.status = 'INFRA_FAILED' }
    $exitCode = 2
} finally {
    try {
        Assert-NoReparse $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output ownership changed.' }
        foreach ($child in $processes) { if (-not $child.HasExited) { throw 'Owned child is still active.' } }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and (($_.CommandLine -and
                $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0) -or
                ($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)))
        })
        if ($consumers.Count) { throw 'An active process references the output.' }
        foreach ($path in $scratch) {
            $absolute = [IO.Path]::GetFullPath($path)
            if ([IO.Path]::GetDirectoryName($absolute) -ine $output) { throw 'Cleanup target is outside owned output.' }
            if (-not (Test-Path -LiteralPath $absolute)) { continue }
            Assert-NoReparse $absolute
            if ((Get-Acl -LiteralPath $absolute).Owner -ne $owner) { throw "Scratch ownership changed: $absolute" }
            Remove-Item -LiteralPath $absolute -Force
        }
        $result.cleanup = 'GENERATED_SOURCES_AND_EXE_REMOVED_LOGS_RETAINED'
    } catch {
        $result.cleanup = 'BLOCKED'
        $result.cleanupError = $_.Exception.Message
        $exitCode = 2
    }
    foreach ($child in $processes) { $child.Dispose() }
    $result.runnerExit = $exitCode
    [IO.File]::WriteAllText((Join-Path $output 'result.json'), ($result | ConvertTo-Json -Depth 6),
        [Text.UTF8Encoding]::new($false))
}
Write-Output "GUNSOUL_REVIVAL_RESULT=$output/result.json status=$($result.status) cleanup=$($result.cleanup)"
exit $exitCode
