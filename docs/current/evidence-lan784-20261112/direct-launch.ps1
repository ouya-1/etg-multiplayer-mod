param([Parameter(Mandatory)][ValidateSet('cli', 'entry', 'family')][string]$Suite)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$root = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-lan784-f9'
$entry = switch ($Suite) {
    'cli' { 'test_lan_command_line.ps1' }
    'entry' { 'test_lan_connection_entry.ps1' }
    'family' { 'test_lan_address_family.ps1' }
}
$outputName = switch ($Suite) {
    'cli' { 'lan784-check2-direct-20261112-f9' }
    'entry' { 'lan784-entry2-direct-20261112-f9' }
    'family' { 'lan784-family2-direct-20261112-f9' }
}
$out = Join-Path $root ('build\' + $outputName)
$null = Get-Item -LiteralPath $root
if (Test-Path -LiteralPath $out) { throw 'OUTPUT_ALREADY_EXISTS' }
# Run in this PowerShell process: no waiting parent CommandLine contains Out.
# The unchanged runner still checks every other consumer and owns its cleanup.
& (Join-Path $root ('tests\' + $entry)) -SourceRoot $root -Out $out
Write-Output ('DIRECT_CHECK_COMPLETED suite=' + $Suite + ' output=' + $out)
