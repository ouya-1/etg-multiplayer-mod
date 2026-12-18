#requires -Version 7.0
# #643：0xDB 玩家围巾网格包的离线布局/边界测试。真源常量从协议文件读出再生成桩。
param([string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
function Resolve-EtgmSrc([string]$fileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $project 'src') -Recurse -File -Force -Filter $fileName)
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0].FullName
}
$run = if ($OutputDirectory) { $OutputDirectory } else { Join-Path ([IO.Path]::GetTempPath()) 'scarf-mesh-wire' }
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
$sources = @((Resolve-EtgmSrc 'EtgMultiplayerScarfMeshWire.cs'),
    (Join-Path $PSScriptRoot 'ScarfMeshWireTests.cs'), (Join-Path $run 'MagicStub.cs'))
$exe = Join-Path $run 'ScarfMeshWireTests.exe'
& $csc /nologo /noconfig /langversion:5 /target:exe ("/reference:" + (Join-Path (Split-Path -Parent $csc) 'System.dll')) ("/out:" + $exe) $sources
if ($LASTEXITCODE -ne 0) { throw 'COMPILE_FAILED(ScarfMeshWire)' }
& $exe
if ($LASTEXITCODE -ne 0) { throw 'TEST_FAILED(ScarfMeshWire)' }
Write-Output ('MAX_INNER_PAYLOAD=' + $maxInner)
Write-Output ('OUTPUT_DIRECTORY=' + $run)
