# #370 离线回归 runner：真实 CaptureHelmetDrop / HelmetIndexFor / BeginDebrisCapture /
# EndDebrisCapture / FlattenDebrisSources / IndexOfDebrisSource / EnemyIdForActor /
# NoteDeathDropDeathId / DeathDropIdForInstance。
#
# 结果边界（必读，不得外推）：
#   - 本脚本只读源文件，只把产品源里**这些方法**逐字切出来编译；不加载游戏、不构建插件、
#     不跑原生、不跑实机。
#   - Unity 的 Vector2/Vector3/Mathf/Time/GameObject 形状由 tests/EnemyHelmetCaptureTests.cs 提供，
#     只够满足切片调用形状，不是引擎真实执行；ShardTriggerForce / StartingHeightOf 在该文件里是
#     仅辅助记录形状的桩，不模拟原生 Trigger、不发送、不模拟客机回放。
#   - 因此本 suite 全部通过 ≠ 原生通过 ≠ 产品验收。
#   - -ProductSource 指向旧产品源时，按所选基线在零号或移除后的死亡归属用例变红，
#     这是 red control；它不是新的验收结论，也不改变 candidate。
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

function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

$ErrorActionPreference = 'Stop'

$project = if ($RepoRoot) { [IO.Path]::GetFullPath($RepoRoot) } else { Split-Path -Parent $PSScriptRoot }

if (-not $ProductSource) { $ProductSource = Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerEnemyDeathDrop.cs' }
if (-not $ModSource) { $ModSource = Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerMod.cs' }
if (-not $WireSource) { $WireSource = Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerEnemyDeathDropWire.cs' }
if (-not $EntitySource) { $EntitySource = Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerEntityIds.cs' }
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

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "缺少 csc：$csc" }

foreach ($path in @($ProductSource, $ModSource, $WireSource, $EntitySource, $TestSource, $csc)) {
    if (-not (Test-Path -LiteralPath $path)) { throw "缺少输入文件：$path" }
}

$deathDropSource = [IO.File]::ReadAllText($ProductSource, $utf8)

# 切片锚点：签名逐字匹配 + 方法体首个独占一行的 8 空格 "}" 作为结尾。
# 产品源方法都在类体内（缩进 8 空格），内部块至少 12 空格，所以首个 8 空格 "}" 就是方法收尾。
$beginDebrisPattern = '(?ms)^[ \t]*private[ \t]+void[ \t]+BeginDebrisCapture[ \t]*\([ \t]*\)[ \t]*\r?\n[ \t]*\{.*?^[ ]{8}\}[ \t]*\r?$'
$endDebrisPattern = '(?ms)^[ \t]*private[ \t]+void[ \t]+EndDebrisCapture[ \t]*\(ExplosionDebrisLauncher[ \t]+launcher[ \t]*\)[ \t]*\r?\n[ \t]*\{.*?^[ ]{8}\}[ \t]*\r?$'
$flattenDebrisPattern = '(?ms)^[ \t]*private[ \t]+static[ \t]+List<DebrisObject>[ \t]+FlattenDebrisSources[ \t]*\(AIActor[ \t]+actor[ \t]*\)[ \t]*\r?\n[ \t]*\{.*?^[ ]{8}\}[ \t]*\r?$'
$indexDebrisPattern = '(?ms)^[ \t]*private[ \t]+static[ \t]+int[ \t]+IndexOfDebrisSource[ \t]*\(List<DebrisObject>[ \t]+sources[ \t]*,[ \t]*DebrisObject[ \t]+spawned[ \t]*\)[ \t]*\r?\n[ \t]*\{.*?^[ ]{8}\}[ \t]*\r?$'
$captureHelmetPattern = '(?ms)^[ \t]*private[ \t]+void[ \t]+CaptureHelmetDrop[ \t]*\(HelmetController[ \t]+helmet[ \t]*,[ \t]*Vector2[ \t]+finalDamageDirection[ \t]*\)[ \t]*\r?\n[ \t]*\{.*?^[ ]{8}\}[ \t]*\r?$'
$helmetIndexPattern = '(?ms)^[ \t]*private[ \t]+static[ \t]+int[ \t]+HelmetIndexFor[ \t]*\(AIActor[ \t]+actor[ \t]*,[ \t]*HelmetController[ \t]+helmet[ \t]*\)[ \t]*\r?\n[ \t]*\{.*?^[ ]{8}\}[ \t]*\r?$'
$noteDeathIdPattern = '(?ms)^[ \t]*private[ \t]+void[ \t]+NoteDeathDropDeathId[ \t]*\(int[ \t]+deathInstance[ \t]*,[ \t]*int[ \t]+id[ \t]*\)[ \t]*\r?\n[ \t]*\{.*?^[ ]{8}\}[ \t]*\r?$'
$deathIdForPattern = '(?ms)^[ \t]*private[ \t]+int[ \t]+DeathDropIdForInstance[ \t]*\(int[ \t]+deathInstance[ \t]*\)[ \t]*\r?\n[ \t]*\{.*?^[ ]{8}\}[ \t]*\r?$'

$modText = [IO.File]::ReadAllText($ModSource, $utf8)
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

$beginDebris = Get-MethodSlice $deathDropSource $beginDebrisPattern 'BeginDebrisCapture'
$endDebris = Get-MethodSlice $deathDropSource $endDebrisPattern 'EndDebrisCapture'
$flattenDebris = Get-MethodSlice $deathDropSource $flattenDebrisPattern 'FlattenDebrisSources'
$indexDebris = Get-MethodSlice $deathDropSource $indexDebrisPattern 'IndexOfDebrisSource'
$captureHelmet = Get-MethodSlice $deathDropSource $captureHelmetPattern 'CaptureHelmetDrop'
$helmetIndex = Get-MethodSlice $deathDropSource $helmetIndexPattern 'HelmetIndexFor'
$noteDeathId = Get-MethodSlice $deathDropSource $noteDeathIdPattern 'NoteDeathDropDeathId'
$deathIdFor = Get-MethodSlice $deathDropSource $deathIdForPattern 'DeathDropIdForInstance'
$enemyIdFor = Get-MethodSlice $modText $enemyIdPattern 'EnemyIdForActor'
foreach ($line in $script:sliceLog) { Write-Output $line }

# 被切出的真实方法必须真的走到被测实现，防止切片锚点滑到同名桩上。
if ($beginDebris -notmatch 'StaticReferenceManager\.AllDebris') { throw '切片异常：BeginDebrisCapture 未枚举 AllDebris' }
if ($endDebris -notmatch 'CaptureDeathDrop\(record\);') { throw '切片异常：EndDebrisCapture 未调用 CaptureDeathDrop' }
if ($endDebris -notmatch 'FlattenDebrisSources\(actor\)') { throw '切片异常：EndDebrisCapture 未调用 FlattenDebrisSources' }
if ($endDebris -notmatch 'IndexOfDebrisSource\(sources, debris\)') { throw '切片异常：EndDebrisCapture 未调用 IndexOfDebrisSource' }
if ($flattenDebris -notmatch 'GetComponentsInChildren<ExplosionDebrisLauncher>\(true\)') { throw '切片异常：FlattenDebrisSources 未枚举 ExplosionDebrisLauncher' }
if ($indexDebris -notmatch 'prefab\.gameObject\.name') { throw '切片异常：IndexOfDebrisSource 未按预制体名匹配' }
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
$sliceText = $header + $beginDebris + [Environment]::NewLine + $endDebris + [Environment]::NewLine +
    $flattenDebris + [Environment]::NewLine + $indexDebris + [Environment]::NewLine +
    $captureHelmet + [Environment]::NewLine + $helmetIndex + [Environment]::NewLine +
    $noteDeathId + [Environment]::NewLine + $deathIdFor + [Environment]::NewLine +
    $enemyIdFor + [Environment]::NewLine + $footer
[IO.File]::WriteAllText($sliceFile, $sliceText, $utf8)

$exe = Join-Path $out 'EnemyHelmetCapture.exe'
$compileSources = @($sliceFile, $TestSource, $WireSource, $EntitySource, (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerProjectileWire.cs') | ForEach-Object { [IO.Path]::GetFullPath($_) })

Write-Output ("ENEMY-HELMET-CAPTURE-RUNNER product=" + [IO.Path]::GetFullPath($ProductSource))
Write-Output ("ENEMY-HELMET-CAPTURE-RUNNER mod=" + [IO.Path]::GetFullPath($ModSource))
Write-Output ("ENEMY-HELMET-CAPTURE-RUNNER wire=" + [IO.Path]::GetFullPath($WireSource))
Write-Output ("ENEMY-HELMET-CAPTURE-RUNNER entity=" + [IO.Path]::GetFullPath($EntitySource))
Write-Output ("ENEMY-HELMET-CAPTURE-RUNNER test=" + [IO.Path]::GetFullPath($TestSource))
Write-Output ("ENEMY-HELMET-CAPTURE-RUNNER runner=" + $PSCommandPath)
Write-Output ("ENEMY-HELMET-CAPTURE-RUNNER csc=" + $csc)
Write-Output ("ENEMY-HELMET-CAPTURE-RUNNER output=" + $out)

$compilerOutput = & $csc -nologo -noconfig -utf8output -codepage:65001 -langversion:5 -r:System.Core.dll -r:System.dll "-out:$exe" @compileSources 2>&1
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

if ($runExit -ne 0) {
    Write-Output 'ENEMY-HELMET-CAPTURE-RUNNER FAIL assertions'
    Write-Output ("ENEMY-HELMET-CAPTURE-RUNNER out=" + $out)
    exit 1
}
Write-Output 'ENEMY-HELMET-CAPTURE-RUNNER OK'
Write-Output ("ENEMY-HELMET-CAPTURE-RUNNER out=" + $out)
exit 0
