#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$DevolverFixturePath = (Join-Path $PSScriptRoot 'DevolverTests.cs'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none','missing-capture','missing-owner-hook','missing-deferred','early-send','reverse-order',
        'probability','wrong-lethal','lost-partial','unknown-fallback','recheck-status-death','lost-finalizer')]
    [string]$NegativeControl = 'none'
)
& (Join-Path $PSScriptRoot 'test_freeze_hits.ps1') -SourceDirectory $SourceDirectory -DevolverFixturePath $DevolverFixturePath `
    -GameDirectory $GameDirectory -OutputDirectory $OutputDirectory -Suite HealthFire -HealthNegativeControl $NegativeControl
