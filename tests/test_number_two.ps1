#requires -Version 7.0
param(
    [string]$OutputDirectory,
    [string]$SourceDirectory,
    [string]$SourceRevision
)

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = $project }
$sourceRoot = [IO.Path]::GetFullPath((Resolve-Path -LiteralPath $SourceDirectory).Path)
$relative = 'src/EtgMultiplayerLifecycle.cs'
if ($SourceRevision) {
    $source = (& git -C $sourceRoot show ("${SourceRevision}:${relative}")) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw "git show failed for $SourceRevision`:$relative" }
} else {
    $source = [IO.File]::ReadAllText((Join-Path $sourceRoot $relative))
}
function Extract-Method([string]$signature) {
    $start = $source.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $source.IndexOf($signature, $start + $signature.Length, [StringComparison]::Ordinal) -ge 0) {
        throw "Expected one method: $signature"
    }
    $brace = $source.IndexOf('{', $start)
    if ($brace -lt 0) { throw "Method body missing: $signature" }
    $depth = 0
    for ($index = $brace; $index -lt $source.Length; $index++) {
        if ($source[$index] -eq '{') { $depth++ }
        elseif ($source[$index] -eq '}') {
            $depth--
            if ($depth -eq 0) { return $source.Substring($start, $index - $start + 1) }
        }
    }
    throw "Method body unbalanced: $signature"
}
$methods = @(
    Extract-Method '        private bool CoopSlotConnected(int slot)'
    Extract-Method '        private bool IsCoopDown(int slot)'
    Extract-Method '        private bool CoopTeamWiped(int fallingSlot)'
) -join "`r`n`r`n"
$waitReason = [regex]::Match($source, '(?m)^        private const byte LifeReasonMidRunWait = [^;]+;')
if ($methods.Contains('LifeReasonMidRunWait') -and -not $waitReason.Success) { throw 'MIDRUN_WAIT_REASON_MISSING' }
$methods += "`r`n" + $waitReason.Value
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'NumberTwoTests.cs'))
$insertion = $fixture.IndexOf('        private static EtgMultiplayerPlugin Configure(', [StringComparison]::Ordinal)
if ($insertion -lt 0) { throw 'Fixture insertion point missing' }
$combined = $fixture.Substring(0, $insertion) + $methods + "`r`n`r`n" + $fixture.Substring($insertion)

if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path ([IO.Path]::GetTempPath()) ('etgm517-' + [guid]::NewGuid().ToString('N'))
}
$run = [IO.Path]::GetFullPath($OutputDirectory)
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
if (-not $run.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -or
    (Split-Path -Leaf $run) -notmatch '^etgm517-[0-9a-fA-F-]{32,36}$') {
    throw 'Output must be a fresh etgm517-<GUID> directory below TEMP'
}
if (Test-Path -LiteralPath $run) { throw 'Output directory must be fresh' }
$ancestor = [IO.Path]::GetDirectoryName($run)
while ($ancestor) {
    if (((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
        throw "Reparse point in output ancestor: $ancestor"
    }
    $ancestor = [IO.Path]::GetDirectoryName($ancestor)
}
$null = New-Item -ItemType Directory -Path $run
$generated = Join-Path $run 'ExtractedNumberTwo.cs'
$exe = Join-Path $run 'NumberTwoTests.exe'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$compileLog = Join-Path $run 'compile.log'
$testLog = Join-Path $run 'test.log'
$compileExit = $null
$testExit = $null
$checks = $null
$failures = $null
$commonChecks = $null
$commonFailures = $null
$failedNames = @()
$summary = $null
$executionError = $null
$cleanupError = $null
$cleanup = @()
$consumerCount = $null
$owner = (Get-Acl -LiteralPath $run).Owner
$outPrefix = $run + [IO.Path]::DirectorySeparatorChar
try {
    [IO.File]::WriteAllText($generated, $combined, (New-Object Text.UTF8Encoding($false)))
    $arguments = @('-nologo', '-utf8output', '-codepage:65001', '-langversion:5', "-out:$exe", $generated)
    if (-not $SourceRevision) {
        $arguments += @('-define:NETWORK_NUMBER_TWO', (Join-Path $sourceRoot 'src/EtgMultiplayerNumberTwo.cs'))
    }
    & $compiler @arguments *> $compileLog
    $compileExit = $LASTEXITCODE
    if ($compileExit -eq 0) {
        $lines = @(& $exe 2>&1 | Tee-Object -FilePath $testLog)
        $testExit = $LASTEXITCODE
        $summaries = @($lines | Select-String '^NUMBER-TWO checks=(\d+) failures=(\d+) commonChecks=(\d+) commonFailures=(\d+) syntheticFakes=true nativeUnityExecution=false$')
        if ($summaries.Count -ne 1) { throw 'Expected one complete test summary' }
        $summary = $summaries[0]
        $checks = [int]$summary.Matches[0].Groups[1].Value
        $failures = [int]$summary.Matches[0].Groups[2].Value
        $commonChecks = [int]$summary.Matches[0].Groups[3].Value
        $commonFailures = [int]$summary.Matches[0].Groups[4].Value
        $failedNames = @($lines | Where-Object { ([string]$_).StartsWith('FAIL ') } |
            ForEach-Object { ([string]$_).Substring(5) })
        if ($checks -le 0 -or $failures -ne $failedNames.Count) { throw 'Summary/check count mismatch' }
    }
} catch {
    $executionError = $_.Exception.Message
} finally {
    try {
        if ((Get-Acl -LiteralPath $run).Owner -ne $owner) { throw 'Output ownership changed' }
        $consumerCount = @((Get-CimInstance Win32_Process) | Where-Object {
            $_.ExecutablePath -eq $exe -or ($_.Name -eq 'csc.exe' -and $_.CommandLine -and
                $_.CommandLine.IndexOf($run, [StringComparison]::OrdinalIgnoreCase) -ge 0)
        }).Count
        if ($consumerCount -ne 0) { throw 'Owned compiler/test remains active' }
        foreach ($path in @($generated, $exe)) {
            if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
                $cleanup += [ordered]@{ name = [IO.Path]::GetFileName($path); status = 'ABSENT' }
                continue
            }
            $absolute = [IO.Path]::GetFullPath($path)
            if (-not $absolute.StartsWith($outPrefix, [StringComparison]::OrdinalIgnoreCase)) { throw 'Cleanup escaped output' }
            $item = Get-Item -LiteralPath $absolute -Force
            if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or
                -not [string]::Equals((Get-Acl -LiteralPath $absolute).Owner, $owner, [StringComparison]::OrdinalIgnoreCase)) {
                throw "Unexpected cleanup ownership/reparse point: $absolute"
            }
            $stream = [IO.File]::Open($absolute, [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
            $stream.Dispose()
            Remove-Item -LiteralPath $absolute -Force
            $cleanup += [ordered]@{ name = $item.Name; status = 'REMOVED' }
        }
    } catch {
        $cleanupError = $_.Exception.Message
    }
}
$testStatus = if ($null -ne $compileExit -and $compileExit -eq 0 -and $null -ne $testExit -and $testExit -eq 0 -and
    $null -ne $failures -and $failures -eq 0 -and -not $executionError) { 'PASS' } else { 'FAIL' }
$result = [ordered]@{
    test = 'number-two'
    status = if ($cleanupError) { 'BLOCKED_CLEANUP' } else { $testStatus }
    testStatus = $testStatus
    sourceMode = if ($SourceRevision) { 'baseline' } else { 'current' }
    sourceDirectory = $sourceRoot
    sourceRevision = if ($SourceRevision) { $SourceRevision } else { $null }
    outputDirectory = $run
    syntheticFakes = $true
    nativeUnityExecution = $false
    compileExit = $compileExit
    testExit = $testExit
    checks = $checks
    failures = $failures
    commonChecks = $commonChecks
    commonFailures = $commonFailures
    failedNames = $failedNames
    summary = if ($summary) { $summary.ToString() } else { $null }
    executionError = $executionError
    cleanup = $cleanup
    cleanupConsumers = $consumerCount
    cleanupError = $cleanupError
    retained = @('result.json', 'compile.log') + $(if (Test-Path -LiteralPath $testLog) { @('test.log') } else { @() })
}
$resultPath = Join-Path $run 'result.json'
$result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $resultPath -Encoding utf8
Write-Output "NUMBER-TWO-RESULT $resultPath"
if ($result.status -ne 'PASS') { exit 1 }
exit 0
