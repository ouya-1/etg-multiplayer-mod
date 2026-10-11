$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root ('build/room-lighting-integration-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$paths = @('src/EtgMultiplayerRoomLighting.cs','src/EtgMultiplayerRoomLightingVisual.cs',
    'src/EtgMultiplayerLightingEnumerator.cs','src/EtgMultiplayerRoomLightingWire.cs',
    'src/EtgMultiplayerProtocol.cs','src/EtgMultiplayerReliableStream.cs',
    'tests/RoomLightingIntegrationTests.cs','tests/test_room_lighting_integration.ps1')
foreach ($path in $paths) { Copy-Item -LiteralPath (Join-Path $root $path) -Destination $out }
$inputs = @(Get-ChildItem -LiteralPath $out -File)
$inputs | Get-FileHash | Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation
$files = @(Get-ChildItem -LiteralPath $out -Filter '*.cs' -File | ForEach-Object FullName)
$exe = Join-Path $out 'test.exe'
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -langversion:5 "-out:$exe" @files
if ($LASTEXITCODE -ne 0) { throw 'Lighting integration compile failed' }
& $exe | Tee-Object -FilePath (Join-Path $out 'result.log')
if ($LASTEXITCODE -ne 0) { throw 'Lighting integration regression failed' }
Write-Output "ROOM-LIGHTING-INTEGRATION PASS $out"
