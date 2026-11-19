param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$SourceDirectory = '',
    [switch]$Related
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$selection = if ($Related) { '' } else { 'child-' }
& (Join-Path $PSScriptRoot 'test_authored_audio_capture.ps1') `
    -GameDirectory $GameDirectory -SourceDirectory $SourceDirectory `
    -OutputDirectory $OutputDirectory -Label child1278 `
    -Journal -Transport -Playback -Child -Only $selection
