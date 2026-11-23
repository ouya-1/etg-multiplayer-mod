#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$DevolverFixturePath = (Join-Path $PSScriptRoot 'DevolverTests.cs'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none','missing-projectile-transpiler','missing-beam-transpiler','missing-deferred',
        'lost-vfx','wrong-lethal','reverse-order','probability','accumulate-timer','skip-uninterruptible',
        'missing-stun-owner','missing-beam-decay','recheck-status-death')]
    [string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'test_freeze_hits.ps1') -SourceDirectory $SourceDirectory `
    -DevolverFixturePath $DevolverFixturePath -GameDirectory $GameDirectory -OutputDirectory $OutputDirectory `
    -Suite Stun -StunNegativeControl $NegativeControl
