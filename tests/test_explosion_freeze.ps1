#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$DevolverFixturePath = (Join-Path $PSScriptRoot 'DevolverTests.cs'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none','missing-freeze-transpiler','missing-finalizer')]
    [string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'test_freeze_hits.ps1') -SourceDirectory $SourceDirectory `
    -DevolverFixturePath $DevolverFixturePath -GameDirectory $GameDirectory -OutputDirectory $OutputDirectory `
    -Suite ExplosionFreeze -ExplosionNegativeControl $NegativeControl
