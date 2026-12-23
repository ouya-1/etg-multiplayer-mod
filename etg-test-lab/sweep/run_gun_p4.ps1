#requires -Version 7.0
param(
    [Parameter(Mandatory)][ValidateSet('non_tk2d','charged_melee','lifecycle')][string]$Case,
    [Parameter(Mandatory)][string]$Ids,
    [ValidateSet('headless','desktop')][string]$Mode='headless',
    [string]$CandidateDll='',
    [ValidateRange(1,2147483647)][int]$Seed=892748981,
    [ValidateRange(1,3600)][int]$TimeoutSec=240,
    [string]$OutDir=''
)
$ErrorActionPreference='Stop'
$lab=Split-Path $PSScriptRoot
$Case=$Case.ToLowerInvariant()
if (!$OutDir) { $OutDir=Join-Path "$lab\runs" ((Get-Date -Format yyyyMMdd_HHmmss_fff)+'_gun_p4_'+$Case) }
$OutDir=[IO.Path]::GetFullPath($OutDir,$PWD.ProviderPath)
if ([IO.Path]::GetDirectoryName($OutDir) -ine "$lab\runs" -or (Test-Path -LiteralPath $OutDir) -or
    [IO.Path]::GetFileName($OutDir) -notmatch '^[A-Za-z0-9_-]+$') { throw 'Use a fresh direct child of lab/runs' }
$claimId=[Guid]::NewGuid().ToString('N')
# Child owns validation and its isolated environment. Never grade an existing run.
& pwsh -NoProfile -File "$lab\run_e2e_duo.ps1" -Scenario gun_p4 -P4ClaimId $claimId -P4Case $Case -P4Ids $Ids -Mode $Mode -SkipCompare -OutDir $OutDir -CandidateDll $CandidateDll -Seed $Seed -TimeoutSec $TimeoutSec
$rc=$LASTEXITCODE
$receipt = Join-Path $OutDir '.lab-claim'
if (!(Test-Path -LiteralPath $receipt -PathType Leaf) -or
    ([IO.File]::ReadAllText($receipt) -cne $claimId)) {
    throw 'This launcher did not exclusively acquire OutDir; analysis skipped.'
}
& python -I -S -B "$PSScriptRoot\analyze_gun_p4.py" --run-dir $OutDir --case $Case --seed $Seed --launcher-exit $rc
exit $LASTEXITCODE
