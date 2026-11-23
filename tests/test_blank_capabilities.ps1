#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$DevolverFixturePath = (Join-Path $PSScriptRoot 'DevolverTests.cs'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Alias('NegativeControl')][ValidateSet('none','missing-additional','missing-force','lost-owner','missing-owner-scope','duplicate-effects',
        'missing-gold-transpiler','gold-radius','gold-instance','gold-caps','gold-restore')]
    [string]$BlankNegativeControl = 'none'
)
& (Join-Path $PSScriptRoot 'test_freeze_hits.ps1') -SourceDirectory $SourceDirectory -DevolverFixturePath $DevolverFixturePath `
    -GameDirectory $GameDirectory -OutputDirectory $OutputDirectory -Suite Blank -BlankNegativeControl $BlankNegativeControl
