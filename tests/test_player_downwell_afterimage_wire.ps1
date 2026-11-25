#requires -Version 7.0
param([string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-r12-afterimage-wire-'
try {
    $exe = Join-Path $run.Scratch 'PlayerDownwellAfterImageWireTests.exe'
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $arguments = @('-nologo', '-noconfig', '-langversion:5', '-target:exe', '-utf8output', "-out:$exe",
        "-r:$framework/System.dll", "-r:$framework/System.Core.dll",
        (Join-Path $PSScriptRoot 'PlayerDownwellAfterImageWireTests.cs'),
        (Join-Path $PSScriptRoot 'PlayerDownwellAfterImageWireStubs.cs'))
    $arguments += @('EtgMultiplayerPlayerDownwellAfterImageWire.cs', 'EtgMultiplayerProjectileWire.cs',
        'EtgMultiplayerProtocol.cs', 'EtgMultiplayerTransport.cs', 'EtgMultiplayerTransportPolicy.cs',
        'EtgMultiplayerReliableStream.cs') | ForEach-Object { Join-Path $project "src/$_" }
    $compile = Invoke-OfflineFixtureProcess $run (Join-Path $framework 'csc.exe') $arguments 'compile'
    if ($compile.ExitCode -ne 0) { throw $compile.Text }
    $test = Invoke-OfflineFixtureProcess $run $exe @() 'test'
    Write-Output $test.Text.Trim()
    if ($test.ExitCode -ne 0) { throw 'PlayerDownwellAfterImageWire tests failed.' }
} finally { Remove-OfflineFixtureScratch $run }
