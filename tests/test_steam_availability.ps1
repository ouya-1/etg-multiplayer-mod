param([string]$OutputDirectory = '', [string]$SourceDirectory = '', [switch]$NegativeControl)
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'test_steam_receive_entry.ps1') -Suite Availability `
    -OutputDirectory $OutputDirectory -SourceDirectory $SourceDirectory -NegativeControl:$NegativeControl
