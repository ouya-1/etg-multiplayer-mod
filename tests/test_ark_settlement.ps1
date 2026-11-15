#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [Alias('Out')][Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'client-authority', 'host-authority', 'loading-guard', 'wrong-chest',
        'missing-scene', 'premature-victory', 'block-native', 'missing-entry-hook', 'missing-notice')]
    [string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'test_ark_route.ps1') -Suite entry -SourceDirectory $SourceDirectory `
    -GameDirectory $GameDirectory -OutputDirectory $OutputDirectory -NegativeControl $NegativeControl
