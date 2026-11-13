#requires -Version 7.0
param([string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path ([IO.Path]::GetTempPath()) ('etgm430-circle-' + [Guid]::NewGuid().ToString('N'))
}
$run = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $run) { throw 'Output directory must be new' }
$null = New-Item -ItemType Directory -Path $run
Write-Output "CHALLENGE-CIRCLE-OUTPUT $run"
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources = @(
    'src\EtgMultiplayerChallengeCircleWire.cs',
    'src\EtgMultiplayerChallengeCircle.cs',
    'tests\ChallengeCircleFakes.cs',
    'tests\ChallengeCircleTests.cs'
) | ForEach-Object { Join-Path $project $_ }
$exe = Join-Path $run 'ChallengeCircleTests.exe'
& $compiler -nologo -codepage:65001 -langversion:5 -r:System.dll -r:System.Core.dll "-out:$exe" @sources *> (Join-Path $run 'compile.log')
if ($LASTEXITCODE -ne 0) {
    Get-Content -LiteralPath (Join-Path $run 'compile.log')
    throw 'Challenge Circle fixture compile failed'
}
$output = & $exe 2>&1 | Tee-Object -FilePath (Join-Path $run 'test.log')
$exit = $LASTEXITCODE
$countMatch = [regex]::Match(($output -join "`n"), 'CHALLENGE-CIRCLE-CHECKS (\d+)')
$checks = if ($countMatch.Success) { [int]$countMatch.Groups[1].Value } else { 0 }
@{
    productSources = $sources[0..1]
    fixtureSources = $sources[2..3]
    native = $false
    fullPluginCompile = $false
    exit = $exit
    checks = $checks
    outputDirectory = $run
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
if ($exit -ne 0 -or $checks -eq 0) { throw 'Challenge Circle fixture failed' }
Write-Output "CHALLENGE-CIRCLE-EVIDENCE $run"
