#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$BaselineRevision
)
$ErrorActionPreference = 'Stop'
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory)) { throw 'OUTPUT_MUST_BE_ABSOLUTE_TEMP_PATH' }
$run = [IO.Path]::GetFullPath($OutputDirectory)
if (-not $run.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'OUTPUT_MUST_BE_ABSOLUTE_TEMP_PATH' }
if (Test-Path -LiteralPath $run) { throw 'OUTPUT_NOT_FRESH' }
$null = New-Item -ItemType Directory -Path $run
$source = [IO.Path]::GetFullPath($SourceDirectory)
if ($BaselineRevision) {
    foreach ($name in @('EtgMultiplayerBossActorVisuals.cs', 'EtgMultiplayerBossActorVisualWire.cs')) {
        $text = @(& git -C (Split-Path -Parent $PSScriptRoot) show "${BaselineRevision}:src/$name")
        if ($LASTEXITCODE -ne 0) { throw "BASELINE_SOURCE_MISSING: $name" }
        [IO.File]::WriteAllText((Join-Path $run $name), ($text -join "`n"), [Text.UTF8Encoding]::new($false))
    }
    $source = $run
}
$sources = @(
    (Join-Path $source 'EtgMultiplayerBossActorVisuals.cs'),
    (Join-Path $source 'EtgMultiplayerBossActorVisualWire.cs'),
    (Join-Path $PSScriptRoot 'BossAnimationClockTraceTests.cs'),
    (Join-Path $PSScriptRoot 'TwinsEnrageTests.cs')
)
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $run 'TwinsEnrageTests.exe'
$compileArgs = @('/nologo', '/utf8output', '/langversion:5', '/codepage:65001', '/target:exe',
    '/define:TWINS_ENRAGE', ('/out:' + $exe)) + $sources
$compileOutput = @(& $csc @compileArgs 2>&1 | ForEach-Object { [string]$_ })
$compileExit = $LASTEXITCODE
$result = [ordered]@{
    boundary = 'full BossActorVisuals/Wire with shape stubs; no Unity or game execution'
    sourceDirectory = $source
    baselineRevision = $BaselineRevision
    compileCommand = @($csc) + $compileArgs
    compileExitCode = $compileExit
    compileOutput = $compileOutput
    runCommand = @($exe)
    runExitCode = $null
    runOutput = @()
    checks = $null
    failures = $null
    passed = $false
}
if ($compileExit -eq 0) {
    $result.runOutput = @(& $exe 2>&1 | ForEach-Object { [string]$_ })
    $result.runExitCode = $LASTEXITCODE
    $summary = [regex]::Match(($result.runOutput -join "`n"), 'Twins enrage: (\d+) checks, (\d+) failures\.')
    if ($summary.Success) {
        $result.checks = [int]$summary.Groups[1].Value
        $result.failures = [int]$summary.Groups[2].Value
    }
    $result.passed = $result.runExitCode -eq 0 -and $summary.Success -and $result.failures -eq 0
}
$result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8NoBOM
$compileOutput
$result.runOutput
Write-Output "RESULT=$run/result.json"
if ($compileExit -ne 0) { throw 'COMPILE_FAILED(TwinsEnrage)' }
if (-not $result.passed) { throw 'TEST_FAILED(TwinsEnrage)' }
