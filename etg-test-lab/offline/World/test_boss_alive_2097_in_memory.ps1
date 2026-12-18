#requires -Version 7.0
[CmdletBinding()] param()
$ErrorActionPreference='Stop'
& (Join-Path $PSScriptRoot '../../probes/test_boss_alive_2097.ps1') -InMemoryTransport
