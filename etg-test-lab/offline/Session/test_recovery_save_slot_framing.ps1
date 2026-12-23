#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$contract = Join-Path $PSScriptRoot '../../support/game-dll/Session/test_recovery_save_slot.ps1'
$output = Join-Path ([IO.Path]::GetTempPath()) ('slot-framing-' + [guid]::NewGuid().ToString('N'))
& $contract -FramingOnly -RoslynDirectory $PSHOME -Out $output
if (Test-Path -LiteralPath $output) { throw 'Managed framing must not create a save or runtime fixture directory.' }
