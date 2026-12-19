#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$CandidateRoot = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))),
    [string]$BaselineRevision = '2c5e744a99b3f9b83795ea4913c613b913c92c6f',
    [string]$OutputDirectory = (Join-Path $env:TEMP ('etgm-hover858-' + [guid]::NewGuid().ToString('N')))
)
$ErrorActionPreference = 'Stop'
$CandidateRoot = (Resolve-Path -LiteralPath $CandidateRoot).Path
if ($BaselineRevision -cnotmatch '^[0-9a-fA-F]{7,40}$') { throw 'Baseline must be a local Git revision ID.' }
$tempRoot = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($env:TEMP))
if ($tempRoot -cnotmatch '^[A-Za-z]:\\' -or -not [IO.Path]::IsPathFullyQualified($OutputDirectory)) {
    throw 'Expected local absolute TEMP and output paths.'
}
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
if ([IO.Path]::GetDirectoryName($OutputDirectory) -ine $tempRoot -or (Test-Path -LiteralPath $OutputDirectory)) {
    throw 'OutputDirectory must be a fresh direct child of TEMP.'
}
for ($item = Get-Item -LiteralPath $tempRoot -Force; $item; $item = $item.Parent) {
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked TEMP ancestry.' }
}
Write-Output "OUTPUT_DIRECTORY=$OutputDirectory"
$output = New-Item -ItemType Directory -Path $OutputDirectory
$created = (Get-Item -LiteralPath $OutputDirectory -Force).CreationTimeUtc
$expectedOwner = (Get-Acl -LiteralPath $OutputDirectory).GetOwner([Security.Principal.SecurityIdentifier]).Value
$generated = Join-Path $OutputDirectory 'generated'
$null = New-Item -ItemType Directory -Path $generated
$utf8 = [Text.UTF8Encoding]::new($false)
$commands = [Collections.Generic.List[object]]::new()
$active = [Collections.Generic.Dictionary[int, Diagnostics.Process]]::new()
$sources = @('EtgMultiplayerCompanionsWire.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs')
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$framework = Split-Path -Parent $compiler

function Invoke-Child([string]$Name, [string]$Program, [string[]]$Arguments) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $Program
    $start.WorkingDirectory = $generated
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    $null = $process.Start()
    $active.Add($process.Id, $process)
    $stdout = $process.StandardOutput.ReadToEndAsync()
    $stderr = $process.StandardError.ReadToEndAsync()
    $timedOut = -not $process.WaitForExit(30000)
    if ($timedOut) { $process.Kill($true); $process.WaitForExit() }
    $output = $stdout.GetAwaiter().GetResult()
    $errors = $stderr.GetAwaiter().GetResult()
    $record = [pscustomobject]@{
        name = $Name; program = $Program; arguments = $Arguments; timeoutMs = 30000
        exitCode = $process.ExitCode; timedOut = $timedOut
        stdout = (Join-Path $OutputDirectory "$Name.stdout.log")
        stderr = (Join-Path $OutputDirectory "$Name.stderr.log")
    }
    [IO.File]::WriteAllText($record.stdout, $output, $utf8)
    [IO.File]::WriteAllText($record.stderr, $errors, $utf8)
    $commands.Add($record)
    $null = $active.Remove($process.Id)
    $process.Dispose()
    [Console]::WriteLine("CHILD $Name exit=$($record.exitCode) timedOut=$timedOut")
    if ($timedOut) { throw "$Name exceeded 30000 ms." }
    return [pscustomobject]@{ exitCode = $record.exitCode; output = $output; errors = $errors }
}

$status = 'failed'
$problem = $null
$cleanup = 'not-run'
$observations = [Collections.Generic.List[object]]::new()
try {
    # Extract only the existing literal wire fixture; do not execute its broader/hash-fenced wrapper.
    $oldTest = Join-Path $CandidateRoot 'etg-test-lab/probes/test_gun_sync_fixture.ps1'
    $tokens = $null; $parseErrors = $null
    $ast = [Management.Automation.Language.Parser]::ParseFile($oldTest, [ref]$tokens, [ref]$parseErrors)
    if ($parseErrors.Count -ne 0) { throw 'Existing wire fixture wrapper has syntax errors.' }
    $assignment = @($ast.FindAll({ param($node)
        $node -is [Management.Automation.Language.AssignmentStatementAst] -and
        $node.Left -is [Management.Automation.Language.VariableExpressionAst] -and
        $node.Left.VariablePath.UserPath -ceq 'probeSource'
    }, $true))
    if ($assignment.Count -ne 1) { throw 'Expected one existing probeSource assignment.' }
    $literal = $assignment[0].Right.Expression
    if ($literal -isnot [Management.Automation.Language.StringConstantExpressionAst]) {
        throw 'Existing probeSource is not a literal string.'
    }
    $legacyPath = Join-Path $generated 'HoverWireShapeProbe.cs'
    [IO.File]::WriteAllText($legacyPath, $literal.Value, $utf8)
    $testPath = Join-Path $generated 'CompanionHoverPoseWireTests.cs'
    Copy-Item -LiteralPath (Join-Path $CandidateRoot 'etg-test-lab/offline/Networking/restored/CompanionHoverPoseWireTests.cs') -Destination $testPath

    foreach ($side in @('baseline', 'candidate')) {
        $sideDirectory = Join-Path $generated $side
        $null = New-Item -ItemType Directory -Path $sideDirectory
        $sourcePaths = @()
        $sideSources = $sources
        if ($side -ceq 'candidate') { $sideSources += 'EtgMultiplayerPacketSlice.cs','EtgMultiplayerProjectileWire.cs' }
        foreach ($source in $sideSources) {
            $destination = Join-Path $sideDirectory $source
            if ($side -ceq 'baseline') {
                $gitResult = Invoke-Child "$side-source-$source" 'git' @('--no-optional-locks','--no-lazy-fetch','--no-replace-objects','-c','protocol.allow=never','-C', $CandidateRoot, 'show','--no-ext-diff','--no-textconv', "${BaselineRevision}:src/$source")
                if ($gitResult.exitCode -ne 0) { throw "Cannot read baseline source $source." }
                [IO.File]::WriteAllText($destination, $gitResult.output, $utf8)
                # Source material is disposable, not a raw execution log to retain after cleanup.
                [IO.File]::WriteAllText((Join-Path $OutputDirectory "$side-source-$source.stdout.log"), "Baseline source extracted from Git.\n", $utf8)
            } else {
                $currentPath = Join-Path $CandidateRoot "src/Networking/$source"
                $inputFile = Get-Item -LiteralPath $currentPath -Force
                if ($inputFile.PSIsContainer -or ($inputFile.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Expected ordinary live Networking source: $source" }
                Copy-Item -LiteralPath $inputFile.FullName -Destination $destination
            }
            $sourcePaths += $destination
        }
        foreach ($fixture in @('pose', 'existing-wire')) {
            $exe = Join-Path $sideDirectory "$fixture.exe"
            $fixturePath = if ($fixture -ceq 'pose') { $testPath } else { $legacyPath }
            $compileArguments = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
                "-out:$exe", "-r:$framework\System.dll", "-r:$framework\System.Core.dll", $fixturePath) + $sourcePaths
            if ($side -ceq 'baseline') {
                $compileArguments = @('-define:LEGACY_ZERO_HOVER_SENTINEL') + $compileArguments
            }
            $compile = Invoke-Child "$side-$fixture-compile" $compiler $compileArguments
            if ($compile.exitCode -ne 0) { throw "$side $fixture compilation failed; see raw logs." }
            $run = Invoke-Child "$side-$fixture-run" $exe @()
            if ($fixture -ceq 'existing-wire') {
                if ($run.exitCode -ne 0 -or $run.output -notmatch '(?m)^HOVERWIRE OK\r?$') {
                    throw "$side existing wire regression failed."
                }
                $observations.Add([pscustomobject]@{ side = $side; fixture = $fixture; status = 'passed' })
                continue
            }
            $expectedCalls = if ($side -ceq 'baseline') { 5 } else { 0 }
            $expectedFailures = if ($side -ceq 'baseline') { 1 } else { 0 }
            if ($run.exitCode -ne $expectedFailures -or
                $run.output -notmatch "(?m)^IL WriteHoverPose getBytesCalls=$expectedCalls directArrays=0\r?$" -or
                $run.output -notmatch '(?m)^IL QuantiseHoverRel getBytesCalls=0 directArrays=0\r?$' -or
                $run.output -notmatch "(?m)^SUMMARY checks=\d+ functionalFailures=0 allocationFailures=$expectedFailures failures=$expectedFailures\r?$") {
                throw "$side pose/IL controls failed; see raw logs."
            }
            $observations.Add([pscustomobject]@{ side = $side; fixture = $fixture; functional = 'passed'
                getBytesCalls = $expectedCalls; directArrays = 0
                arrayFreeAssertion = $(if ($side -ceq 'baseline') { 'expected-failure' } else { 'passed' }) })
        }
    }
    $status = 'passed'
} catch {
    $problem = $_.Exception.Message
} finally {
    try {
        # This invocation created these paths; check ownership, ancestors/reparse points and our children before deletion.
        foreach ($process in $active.Values) {
            if (-not $process.HasExited) { throw 'Owned child is still running; generated files retained.' }
        }
        $outputItem = Get-Item -LiteralPath $OutputDirectory -Force
        if ($outputItem.CreationTimeUtc -ne $created -or
            (Get-Acl -LiteralPath $OutputDirectory).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $expectedOwner) {
            throw 'Output ownership changed.'
        }

        $ancestor = Get-Item -LiteralPath $generated -Force
        while ($null -ne $ancestor) {
            if (($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw 'Reparse ancestor; cleanup blocked.' }
            $ancestor = $ancestor.Parent
        }
        foreach ($item in Get-ChildItem -LiteralPath $generated -Force -Recurse) {
            if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw 'Reparse child; cleanup blocked.' }
        }
        Remove-Item -LiteralPath $generated -Recurse -Force -Confirm:$false
        $cleanup = 'generated-source-and-executables-removed'
    } catch {
        $cleanup = 'blocked: ' + $_.Exception.Message
        $status = 'failed'
        $problem = "$problem Cleanup: $($_.Exception.Message)"
    }
    $result = [ordered]@{
        status = $status; candidateRoot = $CandidateRoot; baselineCommit = $BaselineRevision
        sourceInputs = $sources; fixtureInputs = @('etg-test-lab/offline/Networking/restored/CompanionHoverPoseWireTests.cs', 'etg-test-lab/probes/test_gun_sync_fixture.ps1 literal probeSource')
        compiler = $compiler; childTimeoutMs = 30000; commands = @($commands.ToArray())
        observations = @($observations.ToArray()); error = $problem; cleanup = $cleanup
        retained = 'raw compiler/test stdout/stderr and result.json; baseline source-output logs retired'
        limits = 'Own compiled method IL only; not game/shipping IL, measured allocations, GC/FPS, native hover reachability/frequency, or weak-network latency. No WINDOW.'
    }
    [IO.File]::WriteAllText((Join-Path $OutputDirectory 'result.json'), ($result | ConvertTo-Json -Depth 8), $utf8)
}
Write-Output "RESULT status=$status path=$(Join-Path $OutputDirectory 'result.json') cleanup=$cleanup"
if ($status -ne 'passed') { throw $problem }
