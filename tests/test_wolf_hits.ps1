#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$DevolverFixturePath = (Join-Path $PSScriptRoot 'DevolverTests.cs'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none','missing-hook','missing-damage-transpiler','early-send','missing-deferred','zero-apply',
        'wrong-lethal','lost-host-owner','lost-finalizer')][string]$NegativeControl = 'none'
)
& (Join-Path $PSScriptRoot 'test_freeze_hits.ps1') -SourceDirectory $SourceDirectory -DevolverFixturePath $DevolverFixturePath `
    -GameDirectory $GameDirectory -OutputDirectory $OutputDirectory -Suite Wolf -WolfNegativeControl $NegativeControl
