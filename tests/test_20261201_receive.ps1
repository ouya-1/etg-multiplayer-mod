param([string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'))
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $SourceDirectory
$out = Join-Path $project 'build/receive-20261201'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$files = @('Protocol', 'ReliableStream', 'Transport', 'TransportPolicy', 'SteamSocketsNative', 'SteamSocketsTransport', 'StateCoalesce') |
    ForEach-Object { Join-Path $SourceDirectory "EtgMultiplayer$_.cs" }
$files += Join-Path $PSScriptRoot 'steam-sockets/FakeBridgeExports.cs'
$files += Join-Path $PSScriptRoot 'test_20261201_receive.cs'
$exe = Join-Path $out 'Receive20261201.exe'
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -noconfig -langversion:5 -platform:x64 -optimize+ -codepage:65001 -r:System.dll -r:System.Core.dll "-out:$exe" $files
if ($LASTEXITCODE -ne 0) { throw 'RECEIVE_COMPILE_FAILED' }
& $exe $project
if ($LASTEXITCODE -ne 0) { throw 'RECEIVE_TEST_FAILED' }
