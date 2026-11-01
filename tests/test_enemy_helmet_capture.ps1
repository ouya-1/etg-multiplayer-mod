# #370 离线回归 runner：真实 CaptureHelmetDrop / HelmetIndexFor / EnemyIdForActor。
#
# 结果边界（必读，不得外推）：
#   - 本脚本只读源文件，只把产品源里**这三个方法**逐字切出来编译；不加载游戏、不构建插件、
#     不跑原生、不跑实机。
#   - Unity 的 Vector2/Vector3/Mathf/Time/GameObject 形状由 tests/EnemyHelmetCaptureTests.cs 提供，
#     只够满足切片调用形状，不是引擎真实执行；CaptureDeathDrop 是观测桩。
#   - 因此本 suite 全部通过 ≠ 原生通过 ≠ 产品验收。
#   - -ProductSource 指向旧产品源时，同一 suite 应在正控（wire id 0）上变红，这是 red control；
#     它不是新的验收结论，也不改变 candidate。
#   - 不截断方法：每段切片必须唯一命中签名，且以独占一行的 8 空格 "}" 收尾、花括号平衡。
[CmdletBinding()]
param(
    [string]$RepoRoot,
    # 被测 DeathDrop 源；默认本 repo 的当前 candidate。旧源用它做 red control。
    [string]$ProductSource,
    # 其它真实源固定从本 repo 读（本 suite 不替换它们）。
    [string]$ModSource,
    [string]$WireSource,
    [string]$EntitySource,
    [string]$TestSource,
    # 必须全新或为空的编译/运行输出目录；默认 repo/build 下一个带时间戳的新目录。
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'

$project = if ($RepoRoot) { [IO.Path]::GetFullPath($RepoRoot) } else { Split-Path -Parent $PSScriptRoot }

if (-not $ProductSource) { $ProductSource = Join-Path $project 'src\EtgMultiplayerEnemyDeathDrop.cs' }
if (-not $ModSource) { $ModSource = Join-Path $project 'src\EtgMultiplayerMod.cs' }
if (-not $WireSource) { $WireSource = Join-Path $project 'src\EtgMultiplayerEnemyDeathDropWire.cs' }
if (-not $EntitySource) { $EntitySource = Join-Path $project 'src\EtgMultiplayerEntityIds.cs' }
if (-not $TestSource) { $TestSource = Join-Path $project 'tests\EnemyHelmetCaptureTests.cs' }

if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build\enemy-helmet-capture-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + $PID)
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
if ($out -eq $project) { throw "输出目录不能是仓库根：$out" }
if (Test-Path -LiteralPath $out) {
    if ((Get-ChildItem -LiteralPath $out -Force | Measure-Object).Count -gt 0) {
        throw "输出目录必须全新或为空（不覆盖已有产物）：$out"
    }
}
else {
    New-Item -ItemType Directory -Force -Path $out | Out-Null
}

$utf8 = New-Object Text.UTF8Encoding($false)

function Get-Sha([string]$path) {
    if (-not (Test-Path -LiteralPath $path)) { throw "缺少输入文件：$path" }
    return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
}

$runnerPath = $PSCommandPath
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "缺少 csc：$csc" }

$inputs = [ordered]@{
    'product' = $ProductSource
    'mod'     = $ModSource
    'wire'    = $WireSource
    'entity'  = $EntitySource
    'test'    = $TestSource
    'runner'  = $runnerPath
    'csc'     = $csc
}
$before = @{}
foreach ($key in $inputs.Keys) { $before[$key] = Get-Sha $inputs[$key] }

$deathDropSource = [IO.File]::ReadAllText($ProductSource, $utf8)

# 切片锚点：签名逐字匹配 + 方法体首个独占一行的 8 空格 "}" 作为结尾。
# 产品源方法都在类体内（缩进 8 空格），内部块至少 12 空格，所以首个 8 空格 "}" 就是方法收尾。
$captureHelmetPattern = '(?ms)^[ \t]*private[ \t]+void[ \t]+CaptureHelmetDrop[ \t]*\(HelmetController[ \t]+helmet[ \t]*,[ \t]*Vector2[ \t]+finalDamageDirection[ \t]*\)[ \t]*\r?\n[ \t]*\{.*?^[ ]{8}\}[ \t]*\r?$'
$helmetIndexPattern = '(?ms)^[ \t]*private[ \t]+static[ \t]+int[ \t]+HelmetIndexFor[ \t]*\(AIActor[ \t]+actor[ \t]*,[ \t]*HelmetController[ \t]+helmet[ \t]*\)[ \t]*\r?\n[ \t]*\{.*?^[ ]{8}\}[ \t]*\r?$'

$modSource = [IO.File]::ReadAllText($ModSource, $utf8)
$enemyIdPattern = '(?ms)^[ \t]*private[ \t]+int[ \t]+EnemyIdForActor[ \t]*\(AIActor[ \t]+actor[ \t]*\)[ \t]*\r?\n[ \t]*\{.*?^[ ]{8}\}[ \t]*\r?$'

$script:sliceLog = New-Object System.Collections.Generic.List[string]

function Get-MethodSlice([string]$text, [string]$pattern, [string]$name) {
    $found = [regex]::Matches($text, $pattern)
    if ($found.Count -ne 1) {
        throw ("切片不唯一：{0} 命中 {1} 次（要求恰好 1 次；签名或 8 空格方法结尾锚点不匹配即视为截断风险）" -f $name, $found.Count)
    }
    $slice = $found[0].Value
    $open = ([regex]::Matches($slice, '\{')).Count
    $close = ([regex]::Matches($slice, '\}')).Count
    if ($open -ne $close) {
        throw ("切片花括号不平衡（疑似截断）：{0} open={1} close={2}" -f $name, $open, $close)
    }
    if ($slice -notmatch '(?m)^        \}[ \t]*\r?$') {
        throw ("切片未以 8 空格收尾行结束（疑似截断）：{0}" -f $name)
    }
    $script:sliceLog.Add(("SLICE {0} lines={1} openBraces={2} closeBraces={3}" -f $name,
            (([regex]::Matches($slice, '\r?\n')).Count + 1), $open, $close))
    return $slice
}

$captureHelmet = Get-MethodSlice $deathDropSource $captureHelmetPattern 'CaptureHelmetDrop'
$helmetIndex = Get-MethodSlice $deathDropSource $helmetIndexPattern 'HelmetIndexFor'
$enemyIdFor = Get-MethodSlice $modSource $enemyIdPattern 'EnemyIdForActor'
foreach ($line in $script:sliceLog) { Write-Output $line }

# 被切出的真实方法必须真的调用 CaptureDeathDrop / HelmetIndexFor / enemyStates，
# 防止切片锚点滑到同名桩上。
if ($captureHelmet -notmatch 'CaptureDeathDrop\(record\);') { throw '切片异常：CaptureHelmetDrop 未调用 CaptureDeathDrop' }
if ($captureHelmet -notmatch 'HelmetIndexFor\(actor, helmet\)') { throw '切片异常：CaptureHelmetDrop 未调用 HelmetIndexFor' }
if ($helmetIndex -notmatch 'GetComponentsInChildren<HelmetController>\(true\)') { throw '切片异常：HelmetIndexFor 未枚举 HelmetController' }
if ($enemyIdFor -notmatch 'foreach \(KeyValuePair<int, EnemyState> kv in enemyStates\)') { throw '切片异常：EnemyIdForActor 未遍历 enemyStates' }

$sliceFile = Join-Path $out 'EnemyDeathDropSlices.cs'
$header = "// 由 tests/test_enemy_helmet_capture.ps1 从产品源逐字切出，禁止手改。" + [Environment]::NewLine +
    "// 只外包一层 partial 类型与 using；方法体保持原文。" + [Environment]::NewLine +
    "using System;" + [Environment]::NewLine +
    "using System.Collections.Generic;" + [Environment]::NewLine +
    "using UnityEngine;" + [Environment]::NewLine +
    [Environment]::NewLine +
    "namespace EtgMultiplayer" + [Environment]::NewLine +
    "{" + [Environment]::NewLine +
    "    public partial class EtgMultiplayerPlugin" + [Environment]::NewLine +
    "    {" + [Environment]::NewLine
$footer = "    }" + [Environment]::NewLine + "}" + [Environment]::NewLine
$sliceText = $header + $captureHelmet + [Environment]::NewLine + $helmetIndex + [Environment]::NewLine +
    $enemyIdFor + [Environment]::NewLine + $footer
[IO.File]::WriteAllText($sliceFile, $sliceText, $utf8)

$exe = Join-Path $out 'EnemyHelmetCapture.exe'
$compileSources = @($sliceFile, $TestSource, $WireSource, $EntitySource)

Write-Output ("ENEMY-HELMET-CAPTURE-RUNNER product=" + $before['product'])
Write-Output ("ENEMY-HELMET-CAPTURE-RUNNER mod=" + $before['mod'])
Write-Output ("ENEMY-HELMET-CAPTURE-RUNNER wire=" + $before['wire'])
Write-Output ("ENEMY-HELMET-CAPTURE-RUNNER entity=" + $before['entity'])
Write-Output ("ENEMY-HELMET-CAPTURE-RUNNER test=" + $before['test'])
Write-Output ("ENEMY-HELMET-CAPTURE-RUNNER runner=" + $before['runner'])
Write-Output ("ENEMY-HELMET-CAPTURE-RUNNER csc=" + $before['csc'])
Write-Output ("ENEMY-HELMET-CAPTURE-RUNNER output=" + $out)

$compilerOutput = & $csc -nologo -noconfig -utf8output -codepage:65001 -langversion:5 "-out:$exe" $compileSources 2>&1
$compileExit = $LASTEXITCODE
$compilerLines = @($compilerOutput)
$warningLines = @($compilerLines | Where-Object { $_ -match ': warning ' })
foreach ($line in $compilerLines) { Write-Output ('  csc: ' + $line) }
Write-Output ("ENEMY-HELMET-CAPTURE-RUNNER compile actualexit={0} compilerLines={1} warningLines={2}" -f `
        $compileExit, $compilerLines.Count, $warningLines.Count)
if ($compileExit -ne 0) {
    Write-Output 'ENEMY-HELMET-CAPTURE-RUNNER FAIL compile'
    Write-Output ("ENEMY-HELMET-CAPTURE-RUNNER out=" + $out)
    exit 1
}

$runOutput = & $exe 2>&1
$runExit = $LASTEXITCODE
$runLines = @($runOutput)
foreach ($line in $runLines) { Write-Output $line }
Write-Output ("ENEMY-HELMET-CAPTURE-RUNNER run actualexit=" + $runExit)

# 输入在编译/运行期间不得变化；同时记录切片产物自身的身份。
$sliceSha = Get-Sha $sliceFile
$after = @{}
foreach ($key in $inputs.Keys) { $after[$key] = Get-Sha $inputs[$key] }
foreach ($key in $inputs.Keys) {
    if ($before[$key] -ne $after[$key]) {
        Write-Output ("ENEMY-HELMET-CAPTURE-RUNNER FAIL input-changed " + $key + " before=" + $before[$key] + " after=" + $after[$key])
        exit 1
    }
}
Write-Output ("ENEMY-HELMET-CAPTURE-RUNNER slice=" + $sliceSha)

if ($runExit -ne 0) {
    Write-Output 'ENEMY-HELMET-CAPTURE-RUNNER FAIL assertions'
    Write-Output ("ENEMY-HELMET-CAPTURE-RUNNER out=" + $out)
    exit 1
}
Write-Output 'ENEMY-HELMET-CAPTURE-RUNNER OK'
Write-Output ("ENEMY-HELMET-CAPTURE-RUNNER out=" + $out)
exit 0
