#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'skip-pending-gate', 'pending-after-fastpath', 'ignore-f9-result')]
    [string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'test_replace_stop_session.ps1') -SteamPendingSuite `
    -SourceDirectory $SourceDirectory -OutputDirectory $OutputDirectory -NegativeControl $NegativeControl
