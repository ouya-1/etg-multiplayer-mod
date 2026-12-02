#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'replay-early', 'live-reapply', 'topology-bypass', 'retirement-result')]
    [string]$NegativeControl = 'none'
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

$selectedPaths = @('src/EtgMultiplayerGunSoulWorldRecovery.cs', 'src/EtgMultiplayerGunSoulReset.cs',
    'src/EtgMultiplayerGunSoulWorld.cs', 'src/EtgMultiplayerGunSoulResetWire.cs', 'src/EtgMultiplayerMod.cs')
$worldSource = Join-Path $sourceRoot $selectedPaths[0]
$resetSource = Join-Path $sourceRoot $selectedPaths[1]
$roomSource = Join-Path $sourceRoot $selectedPaths[2]
$wireSource = Join-Path $sourceRoot $selectedPaths[3]
$modSource = Join-Path $sourceRoot $selectedPaths[4]
$sliceSource = Join-Path $sourceRoot 'src/EtgMultiplayerPacketSlice.cs'
$selectedPaths += 'src/EtgMultiplayerPacketSlice.cs'
$fixtureSource = Join-Path $PSScriptRoot 'GunSoulWorldRecoveryTests.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
foreach ($path in @($worldSource, $resetSource, $roomSource, $wireSource, $modSource, $sliceSource, $fixtureSource, $compiler)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing input: $path" }
}
Assert-NoReparse $output
$sourceHead = & git -C $sourceRoot rev-parse HEAD
if ($LASTEXITCODE -ne 0) { throw 'Cannot read SourceDirectory Git HEAD.' }
$sourceChanges = @(& git -C $sourceRoot diff HEAD --name-only -- $selectedPaths)
if ($LASTEXITCODE -ne 0) { throw 'Cannot read selected product differences.' }

$expectedCases = @('history-end-required', 'ordered-multipart', 'readiness-barriers', 'room-prototype-barriers',
    'replay-yield', 'live-then-history', 'retirement-history', 'history-end-monotonic', 'wire-shape-gate')
$negativeFailures = @{
    'replay-early' = 'FAIL replay-yield :: replay yield cannot advance history or publish results'
    'live-reapply' = 'FAIL live-then-history :: history must not reset an already applied live plan'
    'topology-bypass' = 'FAIL readiness-barriers :: topology cut blocks replay even when readiness flags are true'
    'retirement-result' = 'FAIL retirement-history :: retirement advances history without a personal result'
}
$scratch = [Collections.Generic.List[string]]::new()
$processes = [Collections.Generic.List[Diagnostics.Process]]::new()
$result = [ordered]@{
    status = 'NOT_RUN'; issues = @(1117, 1118); sourceDirectory = $sourceRoot; sourceHead = $sourceHead
    sourceMode = 'WORKTREE_FILES'; selectedSourceChanges = $sourceChanges; fixture = $fixtureSource
    negativeControl = $NegativeControl; expectedFailure = $negativeFailures[$NegativeControl]; mutations = 0
    compileExit = $null; testExit = $null; runnerExit = 2; cases = 0; checks = 0; caseResults = @()
    failures = @(); errors = @(); extracted = @(); cleanup = 'NOT_RUN'
    nativeUnityExecution = $false; harmonyExecution = $false; window = 'NOT_USED'
    boundaries = @(
        'PSHOME Roslyn extracts nine complete product members; the complete GunSoulResetWire codec is compiled unchanged.'
        'Frame inputs pass through real Encode and TryRead before real ReceiveGunSoulWorldFrame, Tick and Replay.'
        'The deterministic scheduler starts and resumes the real Replay iterator; it never sets history/results/readiness on its behalf.'
        'GunSoulResetRooms is an endpoint call recorder only: native room resets, spawning, AI filtering and chest terminal state are not exercised.'
        'Dungeon room/cell lookup and prototype objects are explicit endpoint data; the readiness decision is the real GunSoulWorldRoomsReady method.'
        'Real ApplyGunSoulWorldRetirement uses substitute Unity objects, interactable lists, trigger maps and Destroy endpoint counters.'
        'SendWorldPacket records bytes; transport, envelope validation, host request/receipt processing and live reset phases outside recovery are not exercised.'
        'No personal journal, native revival, online completion, handshake or hostResume entry path coverage is claimed.'
    )
}
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$exitCode = 2
Write-Output "GUNSOUL_WORLD_OUTPUT=$output"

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
        $worldSource = @('GunSoulWorldObject', 'GunSoulWorldTransfer', 'ReceiveGunSoulWorldFrame',
            'GunSoulWorldRoomsReady', 'ApplyGunSoulWorldRetirement', 'ReplayGunSoulWorldHistory', 'TickGunSoulWorldRecovery')
        $resetSource = @('GunSoulResetPlan')
        $roomSource = @('GunSoulTriggerMap')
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
                if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                    $names = @($_.Declaration.Variables | ForEach-Object { $_.Identifier.ValueText })
                    $names -ccontains $name
                } else { $_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name }
            })
            if ($members.Count -ne 1) { throw "Product member is not unique: $name" }
            $text = $members[0].ToFullString()
            if ($name -eq 'ReplayGunSoulWorldHistory') {
                if ($NegativeControl -eq 'replay-early') {
                    $text = Replace-Once $text 'yield return null;' ''
                    $text = Replace-Once $text 'gunSoulWorldRequestAt = 0f;' "gunSoulWorldRequestAt = 0f;`n            yield return null;"
                    $result.mutations++
                } elseif ($NegativeControl -eq 'live-reapply') {
                    $text = Replace-Once $text 'else if (!gunSoulWorldAppliedPlans.Contains(frame.sequence))' 'else'
                    $result.mutations++
                } elseif ($NegativeControl -eq 'retirement-result') {
                    $text = Replace-Once $text 'if (frame.mode == GunSoulResetWire.History)' 'if (frame.mode == GunSoulResetWire.History || frame.mode == GunSoulResetWire.Retirements)'
                    $result.mutations++
                }
            } elseif ($name -eq 'TickGunSoulWorldRecovery' -and $NegativeControl -eq 'topology-bypass') {
                $text = Replace-Once $text '|| drillRoomAppliedSequence < gunSoulWorldEnd.topologyCut' ''
                $result.mutations++
            }
            $parts.Add($text)
            $result.extracted += @{ file = $path; member = $name;
                line = $tree.GetLineSpan($members[0].Span).StartLinePosition.Line + 1 }
        }
    }
    if ($parts.Count -ne 9 -or $result.mutations -ne [int]($NegativeControl -ne 'none')) {
        throw 'Incomplete extraction or negative control was not applied exactly once.'
    }
    $modTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($modSource))
    if (@($modTree.GetDiagnostics() | Where-Object Severity -eq 'Error').Count) { throw "Product source parse error: $modSource" }
    $completeMethods = @($modTree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'IsCompletePacket'
    })
    if ($completeMethods.Count -ne 1) { throw 'Product IsCompletePacket is not unique.' }
    $gunSoulSections = @($completeMethods[0].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchSectionSyntax] -and
            @($_.Labels | Where-Object { $_.ToString() -ceq 'case GunSoulResetWire.Message:' }).Count -eq 1
    })
    if ($gunSoulSections.Count -ne 1) { throw 'Missing GunSoulResetWire.Message completeness branch.' }
    $parts.Add('private static bool IsCompletePacket(byte[] data) { ' +
        $completeMethods[0].Body.Statements[0].ToString() +
        ' switch (data[4]) { ' + $gunSoulSections[0].ToString() + ' default: return false; } }')
    $productPath = Join-Path $output 'ProductMembers.cs'
    $wirePath = Join-Path $output 'GunSoulResetWire.cs'
    $fixturePath = Join-Path $output 'GunSoulWorldRecoveryTests.cs'
    $executable = Join-Path $output 'GunSoulWorldRecoveryTests.exe'
    foreach ($path in @($productPath, $wirePath, $fixturePath, $executable)) { $scratch.Add($path) }
    $imports = 'using System; using System.Collections; using System.Collections.Generic; using System.Reflection; using Dungeonator; using HarmonyLib; using UnityEngine;'
    [IO.File]::WriteAllText($productPath, $imports + "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
        ($parts -join "`n") + "`n} }", [Text.UTF8Encoding]::new($false))
    Copy-Item -LiteralPath $wireSource -Destination $wirePath
    Copy-Item -LiteralPath $fixtureSource -Destination $fixturePath
    $framework = Split-Path -Parent $compiler
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5',
        "/reference:$(Join-Path $framework 'System.dll')", "/reference:$(Join-Path $framework 'System.Core.dll')",
        "/out:$executable", $productPath, $wirePath, $sliceSource, $fixturePath)
    $compiled = Invoke-Child $compiler $arguments 'compile'
    $result.compileExit = $compiled.exitCode
    if ($compiled.exitCode -ne 0) { $result.status = 'COMPILE_FAILED'; throw 'Compile failure is not behavior evidence.' }
    $ran = Invoke-Child $executable @() 'test'
    $result.testExit = $ran.exitCode
    Write-Output $ran.text
    $lines = @($ran.text -split '\r?\n' | Where-Object { $_ })
    $result.failures = @($lines | Where-Object { $_.StartsWith('FAIL ') })
    $result.errors = @($lines | Where-Object { $_.StartsWith('ERROR ') })
    $summaries = [regex]::Matches($ran.text, '(?m)^GUNSOUL-WORLD cases=(\d+) checks=(\d+) failures=(\d+) errors=(\d+)\r?$')
    if ($summaries.Count -ne 1) { throw 'Missing unique behavior summary.' }
    $result.cases = [int]$summaries[0].Groups[1].Value
    $result.checks = [int]$summaries[0].Groups[2].Value
    $actualCases = @($lines | Where-Object { $_.StartsWith('CASE ') } | ForEach-Object { $_.Substring(5) })
    $differences = @(Compare-Object ($expectedCases | Sort-Object) ($actualCases | Sort-Object))
    if ($result.checks -eq 0 -or $result.cases -ne $expectedCases.Count -or
        $actualCases.Count -ne $expectedCases.Count -or $differences.Count -ne 0 -or
        [int]$summaries[0].Groups[3].Value -ne $result.failures.Count -or
        [int]$summaries[0].Groups[4].Value -ne $result.errors.Count) { throw 'Empty or inconsistent behavior coverage.' }
    $caseResults = [regex]::Matches($ran.text, '(?m)^CASE_RESULT ([a-z-]+) checks=(\d+) failures=(\d+) errors=(\d+)\r?$')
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
    if ($result.errors.Count -ne 0 -or $ran.stderr.Length -ne 0 -or $ran.exitCode -notin @(0, 1)) {
        throw 'Fixture execution error is not negative-control evidence.'
    }
    if ($NegativeControl -eq 'none') {
        if ($ran.exitCode -ne 0 -or $result.failures.Count -ne 0) {
            $result.status = 'BEHAVIOR_FAILED'; $exitCode = 1
        } elseif ($result.checks -lt 60 -or @($result.caseResults | Where-Object checks -lt 5).Count -ne 0) {
            throw 'Successful baseline requires at least 60 checks and five checks in every case.'
        } else { $result.status = 'PASS_SCOPED_CLR'; $exitCode = 0 }
    } elseif ($ran.exitCode -eq 1 -and $result.failures -contains $result.expectedFailure) {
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
Write-Output "GUNSOUL_WORLD_RESULT=$output/result.json status=$($result.status) cleanup=$($result.cleanup)"
exit $exitCode
