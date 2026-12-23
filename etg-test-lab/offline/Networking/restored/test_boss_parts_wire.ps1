function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$out = Join-Path ([IO.Path]::GetTempPath()) 'BossPartsWireTests.exe'
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -codepage:65001 -langversion:5 "-out:$out" `
    (Resolve-EtgmSrc $project 'EtgMultiplayerBossPartsWire.cs') `
    (Resolve-EtgmSrc $project 'EtgMultiplayerProtocol.cs') `
    (Resolve-EtgmSrc $project 'EtgMultiplayerReliableStream.cs') `
    (Join-Path $PSScriptRoot '../../../support/BossPartsWireTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Boss parts wire compilation failed.' }
& $out
if ($LASTEXITCODE -ne 0) { throw 'Boss parts wire failed.' }
