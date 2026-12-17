#requires -Version 7.0
# Without -BaselineDll run a diagnostic only: no paired GREEN is possible.
param(
    [string]$CandidateDll = '',
    [string]$BaselineDll = '',
    [ValidateRange(1,2147483647)][int]$Seed = 892748981,
    [ValidateRange(1,3600)][int]$TimeoutSec = 480,
    [switch]$PressureOnly
)
$ErrorActionPreference = 'Stop'
$lab = Split-Path -Parent $PSScriptRoot
$runner = Join-Path $lab 'run_e2e_duo.ps1'
$stamp = 'king_' + [guid]::NewGuid().ToString('N')
$previous = $env:ETG_LAB_KING_MODE

function Invoke-King([string]$Dll, [string]$Tag, [string]$Mode) {
    $out = Join-Path $lab "runs\$($stamp)_$Tag"
    $env:ETG_LAB_KING_MODE = $Mode
    & $runner -Scenario old_king_perf -Mode desktop -SkipCompare -CandidateDll $Dll `
        -Seed $Seed -TimeoutSec $TimeoutSec -OutDir $out | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "INVALID: duo exit $LASTEXITCODE ($out)" }
    $run = Get-Content -LiteralPath (Join-Path $out 'run.json') -Raw | ConvertFrom-Json
    if ($run.runnerError -or $run.residualEtgCount -ne 0 -or $run.roles.host.exitCode -ne 0 -or $run.roles.client.exitCode -ne 0) {
        throw "INVALID: process/cleanup receipt ($out)"
    }
    return $out
}

try {
    $argv = @('-B', (Join-Path $PSScriptRoot 'analyze_old_king_perf.py'))
    if ($BaselineDll) {
        for ($i = 1; $i -le 3; $i++) {
            $baseline = Invoke-King $BaselineDll "base_$i" 'pressure'
            $candidate = Invoke-King $CandidateDll "candidate_$i" 'pressure'
            $argv += @('--pair', $baseline, $candidate)
        }
    } else {
        $argv += @('--run-dir', (Invoke-King $CandidateDll 'single' 'pressure'))
    }
    if (!$PressureOnly) {
        $argv += @('--battle-dir', (Invoke-King $CandidateDll 'battle' 'battle'))
    }
    & python @argv
    exit $LASTEXITCODE
} finally {
    $env:ETG_LAB_KING_MODE = $previous
}
