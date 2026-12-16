#Requires -Version 7.0
param([string]$Out = '')
function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$run = if ($Out) { $Out } else { Join-Path $project ('build/boss-music-wire-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')) }
if (Test-Path -LiteralPath $run) { throw 'Out must be fresh.' }
$null = New-Item -ItemType Directory -Path $run
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$framework = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$sources = @((Resolve-EtgmSrc $project 'EtgMultiplayerBossMusicWire.cs'),
    (Join-Path $PSScriptRoot 'BossMusicWireTests.cs'), (Join-Path $run 'MagicStub.cs'))
@'
namespace EtgMultiplayer { public static class WireProtocol { public const uint Magic = 0x4D475445; } }
'@ | Set-Content -LiteralPath (Join-Path $run 'MagicStub.cs') -Encoding utf8NoBOM
$exe = Join-Path $run 'BossMusicWireTests.exe'
& $compiler -nologo -noconfig -codepage:65001 -langversion:5 "-out:$exe" `
    "-r:$framework\mscorlib.dll" "-r:$framework\System.dll" "-r:$framework\System.Core.dll" @sources
if ($LASTEXITCODE -ne 0) { throw 'COMPILE_FAILED(BossMusicWire)' }
& $exe 2>&1 | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($LASTEXITCODE -ne 0) { throw 'BOSS_MUSIC_WIRE_FAILED' }
@($sources + $PSCommandPath) | ForEach-Object { Get-FileHash -LiteralPath $_ } | ConvertTo-Json |
    Set-Content -LiteralPath (Join-Path $run 'source-manifest.json')
Write-Output "BOSS_MUSIC_WIRE_EVIDENCE $run"
