$ErrorActionPreference='Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project=Split-Path -Parent $PSScriptRoot
$run=Join-Path $project ('build\statue-eye-wire-'+(Get-Date -Format yyyyMMdd-HHmmss-fff))
$null=New-Item -ItemType Directory -Path $run
$files=@('src\EtgMultiplayerStatueEyeWire.cs','src\EtgMultiplayerProjectileWire.cs','src\EtgMultiplayerStatueTrailWire.cs',
    'src\EtgMultiplayerBeholsterChargeWire.cs',
    'src\EtgMultiplayerProtocol.cs','src\EtgMultiplayerReliableStream.cs','tests\StatueEyeWireTests.cs') |
    ForEach-Object { Join-Path $project $_ }
$files | Get-FileHash | ConvertTo-Json | Set-Content (Join-Path $run 'source-manifest.json') -Encoding utf8
$files | ForEach-Object { Copy-Item -LiteralPath $_ -Destination $run }
$csc="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$exe=Join-Path $run 'StatueEyeWireTests.exe'
& $csc -nologo -codepage:65001 -langversion:5 "-out:$exe" @files
if($LASTEXITCODE -ne 0){throw "Compile failed: $run"}
& $exe | Tee-Object -FilePath (Join-Path $run result.log)
if($LASTEXITCODE -ne 0){throw "Tests failed: $run"}
Write-Output "STATUE-EYE-EVIDENCE $run"
