#requires -Version 7.0
param([string]$CandidateDll='', [int]$TimeoutSec=240, [int]$Seed=892748981, [string]$OutDir='', [switch]$Sustained, [ValidateSet('headless','desktop')][string]$Mode='headless')
$ErrorActionPreference='Stop'
$lab=Split-Path $PSScriptRoot
if (!$OutDir) { $OutDir=Join-Path "$lab\runs" ((Get-Date -Format yyyyMMdd_HHmmss_fff)+'_gun_goop') }
$OutDir=[IO.Path]::GetFullPath($OutDir,$PWD.ProviderPath)
if ([IO.Path]::GetDirectoryName($OutDir) -ine "$lab\runs" -or (Test-Path -LiteralPath $OutDir) -or
    [IO.Path]::GetFileName($OutDir) -notmatch '^[A-Za-z0-9_-]+$') { throw 'Use a fresh direct child of lab/runs' }
$prior=$env:ETG_LAB_GOOP_HOLD
$options=@()
try {
    $env:ETG_LAB_GOOP_HOLD='0'
    if($Sustained){$env:ETG_LAB_GOOP_HOLD='1'; $options+='--sustained'}
    & pwsh -NoProfile -File "$lab\run_e2e_duo.ps1" -Scenario gun_goop -Mode $Mode -SkipCompare -OutDir $OutDir -CandidateDll $CandidateDll -Seed $Seed -TimeoutSec $TimeoutSec
    $rc=$LASTEXITCODE
} finally { $env:ETG_LAB_GOOP_HOLD=$prior }
& python -B -I -S "$PSScriptRoot\analyze_gun_goop.py" --run-dir $OutDir --launcher-exit $rc --seed $Seed @options
exit $LASTEXITCODE
