#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$src = Join-Path (Split-Path -Parent $PSScriptRoot) 'src'
Add-Type -Path @((Join-Path $src 'EtgMultiplayerProtocol.cs'),
    (Join-Path $src 'EtgMultiplayerReliableStream.cs'),
    (Join-Path $PSScriptRoot 'ReliableReceiverMaintenanceTests.cs'))
[ReliableReceiverMaintenanceTests]::Run()
