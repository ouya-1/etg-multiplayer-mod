#requires -Version 7.0
<#
.SYNOPSIS
  One isolated duo: #67/#147, four Bullats, #656 and #607. No live install writes.
.EXAMPLE
  .\run_regression_4bugs.ps1 -ValidateOnly
.EXAMPLE
  .\run_regression_4bugs.ps1 -CandidateDll C:\build\EtgMultiplayerMod.dll
#>
[CmdletBinding()]
param(
    [ValidateSet('headless','desktop')][string]$Mode = 'headless',
    [ValidateRange(1,3600)][int]$TimeoutSec = 240,
    [ValidateRange(1,2147483647)][int]$Seed = 892748981,
    [string]$CandidateDll = '',
    [string]$OutDir = '',
    [switch]$ValidateOnly
)
$ErrorActionPreference = 'Stop'
$lab = Split-Path -Parent $PSScriptRoot
$runs = Join-Path $lab 'runs'
if (-not $OutDir) { $OutDir = Join-Path $runs ((Get-Date -Format yyyyMMdd_HHmmss_fff) + '_regression_4bugs') }
$OutDir = [IO.Path]::GetFullPath($OutDir, $PWD.ProviderPath).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($OutDir) -ine $runs -or
    [IO.Path]::GetFileName($OutDir) -cnotmatch '^[A-Za-z0-9_-]{2,100}$' -or
    (Test-Path -LiteralPath $OutDir)) { throw 'Use a fresh direct child of etg-test-lab\runs.' }

$python = Get-Command python -CommandType Application -ErrorAction Stop | Select-Object -First 1
$launcher = Join-Path $lab 'run_e2e_duo.ps1'
$analyzer = Join-Path $PSScriptRoot 'analyze_regression_4bugs.py'
$params = @{ Scenario = 'pickup_sweep'; PickupIds = '67,147'; Mode = $Mode; Seed = $Seed
    TimeoutSec = $TimeoutSec; OutDir = $OutDir; SkipCompare = $true }
if ($CandidateDll) { $params.CandidateDll = $CandidateDll }
$command = Get-Command -Name $launcher -CommandType ExternalScript
foreach ($key in $params.Keys) {
    if (-not $command.Parameters.ContainsKey($key)) { throw "Launcher lacks -$key." }
}
if ('pickup_sweep' -notin $command.Parameters['Scenario'].Attributes.ValidValues -or
    -not (Test-Path $analyzer -PathType Leaf)) { throw 'Missing pickup_sweep launcher or four-bug analyzer.' }
if ($ValidateOnly) {
    [ordered]@{ scenario = 'regression_4bugs'; launcher = $params; launches = 1
        optIn = 'ETG_LAB_REGRESSION_4BUGS=1'
        cases = @('67,147:host+client','Bullat,Shotgat,Grenat,Spirat','656:host+client','607:host+client')
    } | ConvertTo-Json -Depth 4 -Compress
    exit 0
}

# The unmodified root launcher owns isolation, compilation, process lifetime and log collection.
$previous = $env:ETG_LAB_REGRESSION_4BUGS
$launchExit = 2
try {
    $env:ETG_LAB_REGRESSION_4BUGS = '1'
    & $launcher @params
    $launchExit = $LASTEXITCODE
} catch {
    Write-Warning "Regression launcher: $($_.Exception.Message)"
} finally {
    $env:ETG_LAB_REGRESSION_4BUGS = $previous
}
if (-not (Test-Path -LiteralPath (Join-Path $OutDir 'run.json') -PathType Leaf)) {
    Write-Warning "No completed duo manifest (launcher exit $launchExit)."
    exit 2
}
& $python.Source -I -S -B $analyzer --run-dir $OutDir --launcher-exit $launchExit --seed $Seed
exit $LASTEXITCODE
