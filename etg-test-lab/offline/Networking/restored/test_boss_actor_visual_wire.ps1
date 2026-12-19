#requires -Version 7.0
param([string]$OutputDirectory = '')
function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$run = if ($OutputDirectory) { $OutputDirectory } else { Join-Path ([IO.Path]::GetTempPath()) 'boss-actor-visual-wire' }
New-Item -ItemType Directory -Force -Path $run | Out-Null
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319/csc.exe'
$sources = @((Resolve-EtgmSrc $project 'EtgMultiplayerBossActorVisualWire.cs'),
    (Join-Path $PSScriptRoot '../../../support/BossActorVisualWireTests.cs'), (Join-Path $run 'MagicStub.cs'))
'namespace EtgMultiplayer { public static class WireProtocol { public const uint Magic = 0x4D475445; } }' |
    Set-Content -LiteralPath (Join-Path $run 'MagicStub.cs') -Encoding utf8
$exe = Join-Path $run 'BossActorVisualWireTests.exe'
& $csc /nologo /noconfig /target:exe ("/out:" + $exe) $sources
if ($LASTEXITCODE -ne 0) { throw 'COMPILE_FAILED(BossActorVisualWire)' }
& (Join-Path $run 'BossActorVisualWireTests.exe')
if ($LASTEXITCODE -ne 0) { throw 'TEST_FAILED(BossActorVisualWire)' }
Write-Output ('OUTPUT_DIRECTORY=' + $run)
