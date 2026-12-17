#requires -Version 7.0
param([string]$CandidateDll='', [int]$TimeoutSec=240, [int]$Seed=892748981, [string]$OutDir='')
$ErrorActionPreference='Stop'
$lab=Split-Path $PSScriptRoot
if (!$OutDir) { $OutDir=Join-Path "$lab\runs" ((Get-Date -Format yyyyMMdd_HHmmss_fff)+'_gun_goop') }
$OutDir=[IO.Path]::GetFullPath($OutDir,$PWD.ProviderPath)
if ([IO.Path]::GetDirectoryName($OutDir) -ine "$lab\runs" -or (Test-Path -LiteralPath $OutDir) -or
    [IO.Path]::GetFileName($OutDir) -notmatch '^[A-Za-z0-9_-]+$') { throw 'Use a fresh direct child of lab/runs' }
& pwsh -NoProfile -File "$lab\run_e2e_duo.ps1" -Scenario gun_goop -SkipCompare -OutDir $OutDir -CandidateDll $CandidateDll -Seed $Seed -TimeoutSec $TimeoutSec
$rc=$LASTEXITCODE
& python -B -I -S "$PSScriptRoot\analyze_gun_goop.py" --run-dir $OutDir --launcher-exit $rc --seed $Seed
exit $LASTEXITCODE
