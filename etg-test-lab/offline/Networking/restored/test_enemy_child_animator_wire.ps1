#requires -Version 7.0
# #369：0xD2 通用敌人子动画器帧的离线布局/校验测试。WireProtocol 的两个常量从真源读出再生成桩，
# 不在测试里另抄一份数值。
param([string]$OutputDirectory = '')
function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$run = if ($OutputDirectory) { $OutputDirectory } else { Join-Path ([IO.Path]::GetTempPath()) 'enemy-child-animator-wire' }
New-Item -ItemType Directory -Force -Path $run | Out-Null
$protocol = [IO.File]::ReadAllText((Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerProtocol.cs'))
$budget = [regex]::Match($protocol, 'public const int DatagramBudget = (\d+);')
$envelope = [regex]::Match($protocol, 'public const int EnvelopeSize = (\d+);')
if (-not $budget.Success -or -not $envelope.Success) { throw 'PROTOCOL_CONSTANTS_NOT_FOUND' }
$maxInner = [int]$budget.Groups[1].Value - [int]$envelope.Groups[1].Value
('namespace EtgMultiplayer { public static class WireProtocol { public const uint Magic = 0x4D475445; ' +
    'public const int MaxInnerPayload = ' + $maxInner + '; } }') |
    Set-Content -LiteralPath (Join-Path $run 'MagicStub.cs') -Encoding utf8
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319/csc.exe'
$sources = @((Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerEnemyChildAnimatorWire.cs'),
    (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerProjectileWire.cs'),
    (Join-Path $PSScriptRoot 'EnemyChildAnimatorWireTests.cs'), (Join-Path $run 'MagicStub.cs'))
$exe = Join-Path $run 'EnemyChildAnimatorWireTests.exe'
& $csc /nologo /noconfig /langversion:5 /target:exe ("/reference:" + (Join-Path (Split-Path -Parent $csc) 'System.dll')) ("/out:" + $exe) $sources
if ($LASTEXITCODE -ne 0) { throw 'COMPILE_FAILED(EnemyChildAnimatorWire)' }
& $exe
if ($LASTEXITCODE -ne 0) { throw 'TEST_FAILED(EnemyChildAnimatorWire)' }
Write-Output ('MAX_INNER_PAYLOAD=' + $maxInner)
Write-Output ('OUTPUT_DIRECTORY=' + $run)
