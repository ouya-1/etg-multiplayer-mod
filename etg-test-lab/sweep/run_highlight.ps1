#requires -Version 7.0
param(
    [string]$CandidateDll = '',
    [ValidateRange(1,2147483647)][int]$Seed = 892748981,
    [ValidateRange(1,3600)][int]$TimeoutSec = 180,
    [ValidateSet('desktop','headless')][string]$Mode = 'desktop'
)
$ErrorActionPreference = 'Stop'
$Mode = $Mode.ToLowerInvariant()
$lab = Split-Path -Parent $PSScriptRoot
$runner = Join-Path $lab 'run_e2e_duo.ps1'
$stamp = 'highlight_' + [guid]::NewGuid().ToString('N')
$previousHost = $env:ETG_LAB_HIGHLIGHT_HOST
$previousClient = $env:ETG_LAB_HIGHLIGHT_CLIENT
$previousRun = $env:ETG_LAB_HIGHLIGHT_PREVIOUS

function Invoke-Highlight([string]$Tag) {
    $out = Join-Path $lab "runs\$($stamp)_$Tag"
    & pwsh -NoProfile -File $runner -Scenario highlight -Mode $Mode -SkipCompare -CandidateDll $CandidateDll `
        -Seed $Seed -TimeoutSec $TimeoutSec -OutDir $out | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "INVALID: duo exit $LASTEXITCODE ($out)" }
    $run = Get-Content -LiteralPath (Join-Path $out 'run.json') -Raw | ConvertFrom-Json
    if ($run.runnerError -or $run.residualEtgCount -ne 0 -or $run.roles.host.exitCode -ne 0 -or $run.roles.client.exitCode -ne 0) {
        throw "INVALID: process/cleanup receipt ($out)"
    }
    return $out
}

function Read-Ui([string]$Root, [string]$Role) {
    $eventsFile = Join-Path $Root "$Role.events.ndjson"
    if (!(Test-Path -LiteralPath $eventsFile -PathType Leaf)) { return }
    $rows = @(Get-Content -LiteralPath $eventsFile | Where-Object { $_ -match '"po_highlight"' } |
        ForEach-Object { $_ | ConvertFrom-Json } |
        Where-Object { $_.type -ceq 'po_highlight' -and $_.role -ceq $Role -and $_.payload.stage -ceq 'saved' })
    if ($rows.Count -eq 1 -and $rows[0].payload.saved -is [string] -and $rows[0].payload.saved -cmatch '\A[01]{2}\z') {
        return $rows[0].payload.saved
    }
}

try {
    $env:ETG_LAB_HIGHLIGHT_HOST = $null
    $env:ETG_LAB_HIGHLIGHT_CLIENT = $null
    $env:ETG_LAB_HIGHLIGHT_PREVIOUS = $null
    $first = Invoke-Highlight 'exercise'
    $argv = @('-B', (Join-Path $PSScriptRoot 'analyze_highlight.py'), '--run-dir', $first)
    # The first isolated config is gone. Only transfer these two actual UI
    # booleans per role, never any credentials, paths or production config.
    $env:ETG_LAB_HIGHLIGHT_HOST = Read-Ui $first 'host'
    $env:ETG_LAB_HIGHLIGHT_CLIENT = Read-Ui $first 'client'
    if ($env:ETG_LAB_HIGHLIGHT_HOST -and $env:ETG_LAB_HIGHLIGHT_CLIENT) {
        $sourceRun = [IO.File]::ReadAllText((Join-Path $first '.lab-claim'))
        if ($sourceRun -cnotmatch '\A[0-9a-f]{32}\z') { throw 'INVALID: source run receipt' }
        $env:ETG_LAB_HIGHLIGHT_PREVIOUS = $sourceRun
        $argv += @('--reload-dir', (Invoke-Highlight 'reload'))
    }
    & python @argv
    exit $LASTEXITCODE
} finally {
    $env:ETG_LAB_HIGHLIGHT_HOST = $previousHost
    $env:ETG_LAB_HIGHLIGHT_CLIENT = $previousClient
    $env:ETG_LAB_HIGHLIGHT_PREVIOUS = $previousRun
}
