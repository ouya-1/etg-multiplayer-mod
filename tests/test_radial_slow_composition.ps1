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
$relative = 'src/EtgMultiplayerInstantSlow.cs'
$composition = Join-Path $sourceRoot 'src/EtgMultiplayerRadialSlowComposition.cs'
if ($SourceRevision) {
    $sourceText = (& git -C $sourceRoot show ("${SourceRevision}:${relative}")) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw "git show failed for $SourceRevision`:$relative" }
} else {
    $sourceText = [IO.File]::ReadAllText((Join-Path $sourceRoot $relative))
}
$signature = '        private IEnumerator RadialSlowProgram(AIActor target, float inTime, float holdTime, float outTime,'
$start = $sourceText.IndexOf($signature, [StringComparison]::Ordinal)
if ($start -lt 0 -or $sourceText.IndexOf($signature, $start + $signature.Length, [StringComparison]::Ordinal) -ge 0) {
    throw 'Expected exactly one RadialSlowProgram method'
}
$brace = $sourceText.IndexOf('{', $start)
$depth = 0
$end = -1
for ($index = $brace; $index -lt $sourceText.Length; $index++) {
    if ($sourceText[$index] -eq '{') { $depth++ }
    elseif ($sourceText[$index] -eq '}') {
        $depth--
        if ($depth -eq 0) { $end = $index; break }
    }
}
if ($brace -lt 0 -or $end -lt $brace) { throw 'RadialSlowProgram body is not balanced' }
$method = $sourceText.Substring($start, $end - $start + 1).Replace('SlowTargetAlive(target)',
    'target != null && target.healthHaver != null && !target.healthHaver.IsDead')
$methodLine = ($sourceText.Substring(0, $start) -split "`n").Count
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RadialSlowCompositionTests.cs'))
$anchor = '        internal IEnumerator RunSlow('
$insertion = $fixture.IndexOf($anchor, [StringComparison]::Ordinal)
if ($insertion -lt 0) { throw 'Fixture insertion point not found' }
$combined = $fixture.Substring(0, $insertion) + $method + "`r`n`r`n" + $fixture.Substring($insertion)

if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path ([IO.Path]::GetTempPath()) ('etgm510-' + [guid]::NewGuid().ToString('N'))
}
$run = [IO.Path]::GetFullPath($OutputDirectory)
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
if (-not $run.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -or
    (Split-Path -Leaf $run) -notmatch '^etgm510-[0-9a-fA-F-]{32,36}$') {
    throw 'Output directory must be a fresh etgm510-<GUID> directory below TEMP'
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
$generated = Join-Path $run 'ExtractedRadialSlow.cs'
$exe = Join-Path $run 'RadialSlowCompositionTests.exe'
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
$currentOwner = [Security.Principal.WindowsIdentity]::GetCurrent().Name
$outPrefix = $run + [IO.Path]::DirectorySeparatorChar
try {
    [IO.File]::WriteAllText($generated, $combined, (New-Object Text.UTF8Encoding($false)))
    $arguments = @('-nologo', '-utf8output', '-codepage:65001', '-langversion:5', "-out:$exe", $generated)
    if (-not $SourceRevision) { $arguments += @('-define:COMPOSED_RADIAL_SLOW', $composition) }
    & $compiler @arguments *> $compileLog
    $compileExit = $LASTEXITCODE
    if ($compileExit -eq 0) {
        $testLines = @(& $exe 2>&1 | Tee-Object -FilePath $testLog)
        $testExit = $LASTEXITCODE
        $summaries = @($testLines | Select-String '^RADIAL-SLOW-COMPOSITION checks=(\d+) failures=(\d+) commonChecks=(\d+) commonFailures=(\d+) syntheticFakes=true nativeUnityExecution=false$')
        if ($summaries.Count -ne 1) { throw 'Expected one complete test summary' }
        $summary = $summaries[0]
        $checks = [int]$summary.Matches[0].Groups[1].Value
        $failures = [int]$summary.Matches[0].Groups[2].Value
        $commonChecks = [int]$summary.Matches[0].Groups[3].Value
        $commonFailures = [int]$summary.Matches[0].Groups[4].Value
        $failedNames = @($testLines | Where-Object { ([string]$_).StartsWith('FAIL ') } |
            ForEach-Object { ([string]$_).Substring(5) })
        if ($checks -le 0 -or $failures -ne $failedNames.Count) {
            throw 'Summary does not match executed checks/failure lines'
        }
    }
} catch {
    $executionError = $_.Exception.Message
} finally {
    try {
        $consumerCount = @((Get-CimInstance Win32_Process) | Where-Object {
            $_.ExecutablePath -eq $exe -or ($_.Name -eq 'csc.exe' -and $_.CommandLine -and
                $_.CommandLine.IndexOf($run, [StringComparison]::OrdinalIgnoreCase) -ge 0)
        }).Count
        if ($consumerCount -ne 0) { throw 'Owned compiler or test is still active' }
        foreach ($path in @($generated, $exe)) {
            if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
                $cleanup += [ordered]@{ name = [IO.Path]::GetFileName($path); status = 'ABSENT' }
                continue
            }
            $absolute = [IO.Path]::GetFullPath($path)
            if (-not $absolute.StartsWith($outPrefix, [StringComparison]::OrdinalIgnoreCase)) {
                throw "Cleanup target escaped output: $absolute"
            }
            $item = Get-Item -LiteralPath $absolute -Force
            if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or
                -not [string]::Equals((Get-Acl -LiteralPath $absolute).Owner, $currentOwner, [StringComparison]::OrdinalIgnoreCase)) {
                throw "Unexpected cleanup ownership or reparse point: $absolute"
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
    test = 'radial-slow-composition'
    status = if ($cleanupError) { 'BLOCKED_CLEANUP' } else { $testStatus }
    testStatus = $testStatus
    sourceMode = if ($SourceRevision) { 'baseline' } else { 'current' }
    outputDirectory = $run
    sourceDirectory = $sourceRoot
    sourceRevision = if ($SourceRevision) { $SourceRevision } else { $null }
    methodLine = $methodLine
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
    cleanup = $cleanup
    cleanupConsumers = $consumerCount
    cleanupError = $cleanupError
    executionError = $executionError
    retained = @('result.json', 'compile.log') + $(if (Test-Path -LiteralPath $testLog) { @('test.log') } else { @() })
}
$resultPath = Join-Path $run 'result.json'
$result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $resultPath -Encoding utf8
Write-Output "RADIAL-SLOW-COMPOSITION-RESULT $resultPath"
if ($result.status -ne 'PASS') { exit 1 }
exit 0
