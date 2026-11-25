#requires -Version 7.0
param([switch]$SelfTest, [string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'test_player_burn_burst_pipeline.ps1') -SelfTest:$SelfTest -OutputDirectory $OutputDirectory
exit $LASTEXITCODE
