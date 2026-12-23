#requires -Version 7.0
# #639：0xD7 玩家着火红径向爆点包的离线布局/边界测试。WireProtocol 的两个常量从真源读出再生成桩。
param([string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$run = if ($OutputDirectory) { $OutputDirectory } else { Join-Path ([IO.Path]::GetTempPath()) 'player-burn-burst-wire' }
New-Item -ItemType Directory -Force -Path $run | Out-Null
$protocol = [IO.File]::ReadAllText((Resolve-EtgmSrc 'EtgMultiplayerProtocol.cs'))
$budget = [regex]::Match($protocol, 'public const int DatagramBudget = (\d+);')
$envelope = [regex]::Match($protocol, 'public const int EnvelopeSize = (\d+);')
if (-not $budget.Success -or -not $envelope.Success) { throw 'PROTOCOL_CONSTANTS_NOT_FOUND' }
$maxInner = [int]$budget.Groups[1].Value - [int]$envelope.Groups[1].Value
('namespace EtgMultiplayer { public static class WireProtocol { public const uint Magic = 0x4D475445; ' +
    'public const int MaxInnerPayload = ' + $maxInner + '; } }') |
    Set-Content -LiteralPath (Join-Path $run 'MagicStub.cs') -Encoding utf8
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319/csc.exe'
$sources = @((Resolve-EtgmSrc 'EtgMultiplayerPlayerBurnBurstWire.cs'),
    (Join-Path $PSScriptRoot 'PlayerBurnBurstWireTests.cs'), (Join-Path $run 'MagicStub.cs'))
$exe = Join-Path $run 'PlayerBurnBurstWireTests.exe'
& $csc /nologo /noconfig /langversion:5 /target:exe ("/reference:" + (Join-Path (Split-Path -Parent $csc) 'System.dll')) ("/out:" + $exe) $sources
if ($LASTEXITCODE -ne 0) { throw 'COMPILE_FAILED(PlayerBurnBurstWire)' }
& $exe
if ($LASTEXITCODE -ne 0) { throw 'TEST_FAILED(PlayerBurnBurstWire)' }
Write-Output ('MAX_INNER_PAYLOAD=' + $maxInner)
Write-Output ('OUTPUT_DIRECTORY=' + $run)
