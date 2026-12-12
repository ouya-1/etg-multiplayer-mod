$ErrorActionPreference='Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project=Split-Path -Parent $PSScriptRoot
$run=Join-Path $project ('build\statue-trail-wire-'+(Get-Date -Format yyyyMMdd-HHmmss-fff))
$null=New-Item -ItemType Directory -Path $run
$files=@('src\EtgMultiplayerProjectileWire.cs','src\EtgMultiplayerStatueTrailWire.cs','src\EtgMultiplayerStatueTrailGeometry.cs',
    'src\EtgMultiplayerStatueEyeWire.cs','src\EtgMultiplayerBeholsterChargeWire.cs',
    'src\EtgMultiplayerProtocol.cs','src\EtgMultiplayerReliableStream.cs','tests\StatueTrailWireTests.cs') |
    ForEach-Object { Join-Path $project $_ }
$files | Get-FileHash | ConvertTo-Json | Set-Content (Join-Path $run 'source-manifest.json') -Encoding utf8
$files | ForEach-Object { Copy-Item -LiteralPath $_ -Destination $run }
$csc="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$exe=Join-Path $run 'StatueTrailWireTests.exe'
& $csc -nologo -utf8output -codepage:65001 -langversion:5 "-out:$exe" @files
if($LASTEXITCODE -ne 0){throw "Compile failed: $run"}
& $exe | Tee-Object -FilePath (Join-Path $run 'result.log')
if($LASTEXITCODE -ne 0){throw "Tests failed: $run"}
Write-Output "STATUE-TRAIL-WIRE-EVIDENCE $run"
