#requires -Version 7.0
# #643 模型测试：把产品小 partial（src/EtgMultiplayerScarfMesh.cs）+ 真源 wire 原样编译，
# 只补窄 Unity/游戏类型桩（tests/ScarfMeshModelTests.cs，注明"模型，非 Unity 验收"）。
# 断言全走产品自己的 TickScarfMesh / HandleScarfMesh / HandleScarfMeshUplink /
# ApplyScarfMesh / ReleaseScarfMesh / ReleaseAllScarfMesh。
#
# 支持 -SourceDirectory（默认本 candidate 的 src）以便在给定副本上做变异负控：
#   脚本只读给定目录，绝不写任何 src；输出只进 -OutputDirectory。
param(
    [string]$OutputDirectory = '',
    [string]$SourceDirectory = '',
    [switch]$ExpectFailure
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$source = if ($SourceDirectory) { (Resolve-Path -LiteralPath $SourceDirectory).Path } else { Join-Path $project 'src' }
$run = if ($OutputDirectory) { $OutputDirectory } else { Join-Path $project 'build/scarf-mesh-model' }
$run = [IO.Path]::GetFullPath($run)
[void](New-Item -ItemType Directory -Force -Path $run)

$inputs = @(
    (Join-Path $source 'EtgMultiplayerScarfMesh.cs'),
    (Join-Path $source 'EtgMultiplayerScarfMeshWire.cs'),
    (Join-Path $source 'EtgMultiplayerIdleBroadcastCadence.cs'),
    (Join-Path $PSScriptRoot 'ScarfMeshModelTests.cs'))
foreach ($path in $inputs) { if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw ('missing input: ' + $path) } }

# 生命周期必须走真实入口，不能只直接调用已经会清理的ReleaseScarfMesh。
function Read-ProductMethod([string]$text, [string]$signature) {
    $start = $text.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw ('missing product method: ' + $signature) }
    $open = $text.IndexOf('{', $start)
    $depth = 0
    for ($i = $open; $i -lt $text.Length; $i++) {
        if ($text[$i] -eq '{') { $depth++ }
        elseif ($text[$i] -eq '}') {
            $depth--
            if ($depth -eq 0) { return $text.Substring($start, $i - $start + 1) }
        }
    }
    throw ('unclosed product method: ' + $signature)
}
$session = [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerSession.cs'))
$presentation = [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerPlayerPresentation.cs'))
$lifecycle = (Read-ProductMethod $session 'private void RemoveRemotePlayer(') + "`n" +
    (Read-ProductMethod $presentation 'private void ReleasePresentation(')
$lifecyclePath = Join-Path $run 'ScarfLifecycleBindings.cs'
('using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
    "`n" + $lifecycle + "`n} }") | Set-Content -LiteralPath $lifecyclePath -Encoding utf8
$inputs += $lifecyclePath

# WireProtocol 的两个常量从**给定源**读出再生成桩（不引入协议文件本体，它有大量无关依赖）。
$protocol = [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerProtocol.cs'))
$budget = [regex]::Match($protocol, 'public const int DatagramBudget = (\d+);')
$envelope = [regex]::Match($protocol, 'public const int EnvelopeSize = (\d+);')
if (-not $budget.Success -or -not $envelope.Success) { throw 'PROTOCOL_CONSTANTS_NOT_FOUND' }
$maxInner = [int]$budget.Groups[1].Value - [int]$envelope.Groups[1].Value
('namespace EtgMultiplayer { public static class WireProtocol { public const uint Magic = 0x4D475445; ' +
    'public const int MaxInnerPayload = ' + $maxInner + '; } }') |
    Set-Content -LiteralPath (Join-Path $run 'MagicStub.cs') -Encoding utf8

$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $run 'ScarfMeshModelTests.exe'
& $csc /nologo /noconfig /langversion:5 /target:exe ("/out:" + $exe) $inputs (Join-Path $run 'MagicStub.cs')
if ($LASTEXITCODE -ne 0) { throw 'COMPILE_FAILED(ScarfMeshModel)' }
$output = @(& $exe 2>&1 | ForEach-Object { $_.ToString() })
$output | ForEach-Object { Write-Output $_ }
$exit = $LASTEXITCODE
$failures = @($output | Where-Object { $_ -match '^FAIL ' })
[ordered]@{
    source = $source
    outputDirectory = $run
    exit = $exit
    failures = $failures.Count
    expectFailure = [bool]$ExpectFailure
    nativeUnityExecution = $false
    model = 'stub Unity/game types; product partial compiled verbatim; not Unity acceptance'
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8

if ($ExpectFailure) {
    # 变异负控：必须**因断言失败**退出（exit 1 且有 FAIL 行），编译失败不算捕获。
    if ($exit -eq 1 -and $failures.Count -gt 0) {
        Write-Output ('SCARF-MESH-MODEL NEGATIVE CONFIRMED failures=' + $failures.Count + ' output=' + $run)
        exit 0
    }
    Write-Output ('SCARF-MESH-MODEL NEGATIVE NOT CONFIRMED exit=' + $exit + ' failures=' + $failures.Count)
    exit 1
}
if ($exit -ne 0) { throw ('TEST_FAILED(ScarfMeshModel) exit=' + $exit + ' failures=' + $failures.Count) }
Write-Output ('SCARF-MESH-MODEL PASS output=' + $run)
