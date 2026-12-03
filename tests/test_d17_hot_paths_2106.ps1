#requires -Version 7.0
param([Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$source = Join-Path $root 'src'
if (![IO.Path]::IsPathFullyQualified($OutputDirectory) -or (Test-Path -LiteralPath $OutputDirectory)) {
    throw 'Use a fresh absolute output path'
}
$out = (New-Item -ItemType Directory -Path $OutputDirectory).FullName
$projection = Join-Path $out 'ProductShotBatch.cs'
& (Join-Path $root 'tools/extract_product_members.ps1') -Source $source -Out $projection -Members @{
    'EtgMultiplayerPlayerShotProduction.cs' = @('BuildPlayerShotProductionBatch')
    'EtgMultiplayerPlayerShotLease.cs' = @('PlayerShotHeaderSize')
    'EtgMultiplayerPlayerShots.cs' = @('MsgPlayerShots', 'MsgPlayerShotEnds', 'PlayerShotRecordSize')
}
$files = @($projection, (Join-Path $PSScriptRoot 'D17HotPaths2106Tests.cs'))
$files += @('ProjectileWire', 'CompatShotShellWire', 'ReliableStream', 'Protocol') |
    ForEach-Object { Join-Path $source "EtgMultiplayer$_.cs" }
$compiler = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
$exe = Join-Path $out 'D17HotPaths2106Tests.exe'
& $compiler -nologo -langversion:5 -utf8output -codepage:65001 -optimize+ "-out:$exe" @files 2>&1 |
    Tee-Object -FilePath (Join-Path $out 'compile.log')
if ($LASTEXITCODE) { throw 'D17 fixture compile failed' }
& $exe | Tee-Object -FilePath (Join-Path $out 'checks.txt')
exit $LASTEXITCODE
