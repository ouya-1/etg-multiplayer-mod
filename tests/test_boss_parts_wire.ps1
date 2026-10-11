$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project 'build\BossPartsWireTests.exe'
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -codepage:65001 -langversion:5 "-out:$out" `
    (Join-Path $project 'src\EtgMultiplayerBossPartsWire.cs') `
    (Join-Path $project 'src\EtgMultiplayerProtocol.cs') `
    (Join-Path $project 'src\EtgMultiplayerReliableStream.cs') `
    (Join-Path $PSScriptRoot 'BossPartsWireTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Boss parts wire compilation failed.' }
& $out
if ($LASTEXITCODE -ne 0) { throw 'Boss parts wire failed.' }
