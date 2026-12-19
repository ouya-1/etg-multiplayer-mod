#requires -Version 7.0
# #642：0xDA 可踢物 Interact 音效包的离线布局/边界测试。真源常量从协议文件读出再生成桩。
param([string]$OutputDirectory = '')
function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$run = if ($OutputDirectory) { $OutputDirectory } else { Join-Path ([IO.Path]::GetTempPath()) 'kickable-kick-audio-wire' }
New-Item -ItemType Directory -Force -Path $run | Out-Null
$protocol = [IO.File]::ReadAllText((Resolve-EtgmSrc $project 'EtgMultiplayerProtocol.cs'))
$budget = [regex]::Match($protocol, 'public const int DatagramBudget = (\d+);')
$envelope = [regex]::Match($protocol, 'public const int EnvelopeSize = (\d+);')
if (-not $budget.Success -or -not $envelope.Success) { throw 'PROTOCOL_CONSTANTS_NOT_FOUND' }
$maxInner = [int]$budget.Groups[1].Value - [int]$envelope.Groups[1].Value
('namespace EtgMultiplayer { public static class WireProtocol { public const uint Magic = 0x4D475445; ' +
    'public const int MaxInnerPayload = ' + $maxInner + '; } }') |
    Set-Content -LiteralPath (Join-Path $run 'MagicStub.cs') -Encoding utf8
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319/csc.exe'
$sources = @((Resolve-EtgmSrc $project 'EtgMultiplayerKickableKickAudioWire.cs'),
    (Join-Path $PSScriptRoot '../../../contracts/KickableKickAudioWireTests.cs'), (Join-Path $run 'MagicStub.cs'))
$exe = Join-Path $run 'KickableKickAudioWireTests.exe'
& $csc /nologo /noconfig /langversion:5 /target:exe ("/reference:" + (Join-Path (Split-Path -Parent $csc) 'System.dll')) ("/out:" + $exe) $sources
if ($LASTEXITCODE -ne 0) { throw 'COMPILE_FAILED(KickableKickAudioWire)' }
& $exe
if ($LASTEXITCODE -ne 0) { throw 'TEST_FAILED(KickableKickAudioWire)' }
Write-Output ('MAX_INNER_PAYLOAD=' + $maxInner)
Write-Output ('OUTPUT_DIRECTORY=' + $run)
