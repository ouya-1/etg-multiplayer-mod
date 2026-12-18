param(
    [switch]$Quiet,
    # 默认产品源；只有"证明本套件真的会红"的自检才把它指向注入过洞的副本（不碰 src/）。
    [string]$ProductDir = '',
    # Isolated installations may keep their own Managed and BepInEx reference roots.
    [string]$ReferenceRoot = ''
)
# 离线契约（第 12 轮追加）：`EtgMultiplayerPlugin.TrapSuppressionAllowed` 的**编译期钉子** + **真值表执行** + 常态化负控。
#
# 为什么分两段（本机实测决定，不是偷懒）：
#   * 该函数是 `internal static` ⇒ 只有**与产品源编进同一程序集**
#     才看得见（不需要 `InternalsVisibleTo`，也不碰 `src/`）。这一段给出**编译期引用**：函数被改名/改签名/降可见性
#     ⇒ 契约**编不过** ⇒ 具名红。
#   * 但**执行**同一个程序集里的插件类型**在本机不可行**：调用任何 `EtgMultiplayerPlugin` 静态成员都会触发它的
#     类型初始化器 → `HarmonyLib.AccessTools` → MonoMod（实测：`MonoMod.Utils.ReflectionHelper` 的静态构造抛
#     `AmbiguousMatchException`；补 `MonoMod.Utils.dll` 之后改抛它），而这条链需要 Unity/BepInEx 宿主。
#     所以真值表改为**对产品源里那段函数体本身**执行：测试时从声明该函数的产品源文件 **逐字抽取**
#     该函数的源代码，包进一个最小类编译成 exe 跑断言 —— 逻辑**没有第二份实现**（每次都从产品源抽），
#     而且不需要 Unity/BepInEx。
#   * 负控是**常态化**的：把 `src` 拷一份、把函数体换成历史洞的实现（`return authorityWindowOpen;`）⇒ 真值表那条
#     `(true,false)` **必须**失败；另有一个"改名"变异体 ⇒ 编译期契约**必须编不过**。两者都跑，所以"判据不再红"
#     这件事每次都会被抓到。
$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$root = if ($ReferenceRoot) { [IO.Path]::GetFullPath($ReferenceRoot) } else { Split-Path -Parent $project }
$out = Join-Path $env:TEMP ('next-round\trap-suppression-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$full = [IO.Path]::GetFullPath($out)
$allowed = [IO.Path]::GetFullPath((Join-Path $env:TEMP 'next-round')) + [IO.Path]::DirectorySeparatorChar
if (-not $full.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'test output must be under TEMP/next-round' }

$managed = Join-Path $root 'EtG_Data\Managed'
# 与 `build_and_run.ps1` 的插件构建**同一套引用**；只编到临时目录，绝不覆盖 `build\EtgMultiplayerMod.dll`。
$references = @(
    "$managed\mscorlib.dll", "$managed\System.dll", "$managed\System.Core.dll",
    (Join-Path $root 'BepInEx\core\BepInEx.dll'), (Join-Path $root 'BepInEx\core\0Harmony.dll'),
    "$managed\Assembly-CSharp.dll", "$managed\Assembly-CSharp-firstpass.dll",
    # 2026-10-20（#73 H0 补缺口）：build_and_run.ps1 已加入 PlayMaker（NPC 的 Fsm/FsmStateAction）
    # 与 Physics2DModule；本用例声称“同一套引用”却漏了这两条，全量 src 编译必红 CS0246。
    "$managed\PlayMaker.dll",
    "$managed\UnityEngine.dll", "$managed\UnityEngine.CoreModule.dll",
    "$managed\UnityEngine.ImageConversionModule.dll", "$managed\UnityEngine.PhysicsModule.dll",
    "$managed\UnityEngine.Physics2DModule.dll",
    "$managed\UnityEngine.IMGUIModule.dll", "$managed\UnityEngine.ParticleSystemModule.dll",
    "$managed\UnityEngine.TextRenderingModule.dll",
    # 与 `build_and_run.ps1:16,32` 同一套引用：掉落物信息卡文案的 JSON 装载
    # （`EtgMultiplayerDropInfoToggle.cs` 私有绑定的 `JsonUtility`）需要它。旧列表漏了这条 ⇒
    # "compile-time-contract-compiles" 自检因**夹具缺引用**误报 MISMATCH（非产品红）。
    "$managed\UnityEngine.JSONSerializeModule.dll"
) | ForEach-Object { "-r:$_" }
# In isolated mode fail before source copies/artifacts if the selected game
# references do not exist. Never fall back to a parent or another worktree.
if ($ReferenceRoot) {
    $missing=@($references | ForEach-Object { $_.Substring(3) } | Where-Object { -not [IO.File]::Exists($_) })
    if ($missing.Count) { throw "Missing $($missing.Count) selected game references under $root; first: $($missing[0])" }
}
New-Item -ItemType Directory -Path $full -Force | Out-Null
$compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$contract = Join-Path $PSScriptRoot '../TrapSuppressionContract.cs'
$productDir = if ($ProductDir) { [IO.Path]::GetFullPath($ProductDir) } else { Join-Path $project 'src' }
$productSources = @(Get-ChildItem -LiteralPath $productDir -Recurse -File -Force -Filter '*.cs' | Sort-Object Name | ForEach-Object FullName)
$byName = @{}
foreach ($path in $productSources) {
    $name = [IO.Path]::GetFileName($path)
    if ($byName.ContainsKey($name)) { throw "Ambiguous source basename: $name" }
    $byName[$name] = $path
}
if (!$byName.ContainsKey('EtgMultiplayerProjectiles.cs')) { throw ('product dir has no EtgMultiplayerProjectiles.cs: ' + $productDir) }
# The same declaration moved to a dedicated partial. Both mutation copies must follow its source.
$trapFile = if ($byName.ContainsKey('EtgMultiplayerProjectileTrapBridge.cs')) { 'EtgMultiplayerProjectileTrapBridge.cs' } else { 'EtgMultiplayerProjectiles.cs' }

# 2026-10-20（#73 H0 缺口）：317 个 src/*.cs 的全量 csc 命令行实测 35,179 字符 > Windows
# 32,767 上限 ⇒ CreateProcess 失败（ApplicationFailedException）。改为 response file（.rsp）：
# 只有源列表/引用进 rsp，短选项仍留在命令行；判定与输出不变。
# 注意 -noconfig 不能放进 rsp：csc 会忽略 rsp 里的该选项（CS2023），一旦忽略就落入 csc.cfg 的
# 默认引用，与游戏 Managed 引用重复（CS1703）。所以它必须留在命令行。
function Compile-Response([string]$label, [string]$exe, [string[]]$flags, [string[]]$arguments) {
    $rsp = Join-Path $full ($label + '.rsp')
    $rspLines = New-Object System.Collections.Generic.List[string]
    foreach ($argument in $arguments) {
        $rspLines.Add('"' + ([string]$argument).Replace('"', '\"') + '"')
    }
    [IO.File]::WriteAllLines($rsp, $rspLines, (New-Object Text.UTF8Encoding($false)))
    $log = & $compiler @flags ('@' + $rsp) 2>&1
    return [pscustomobject]@{ exit = $LASTEXITCODE; log = @($log); exe = $exe }
}
function Compile-Sources([string]$exeName, [string[]]$sources) {
    $exe = Join-Path $full $exeName
    $flags = @('-nologo', '-codepage:65001', '-noconfig', '-nostdlib+', '-langversion:5', '-target:exe', "-out:$exe")
    $arguments = @($sources + $contract) + $references
    return Compile-Response $exeName $exe $flags $arguments
}
function Compile-Standalone([string]$exeName, [string[]]$sources, [string[]]$extraReferences) {
    $exe = Join-Path $full $exeName
    $flags = @('-nologo', '-codepage:65001', '-noconfig', '-nostdlib+', '-langversion:5', '-target:exe', "-out:$exe")
    $arguments = @($sources) + @($extraReferences)
    return Compile-Response $exeName $exe $flags $arguments
}
function Run-Exe([string]$exe, [string]$label) {
    $lines = & $exe 2>&1 | ForEach-Object { [string]$_ }
    $exit = $LASTEXITCODE
    # 2026-10-20（#73 H0 后续）：原先用 Write-Output 回显，会被调用处「$truthRun = Run-Exe ...」
    # 的赋值当成函数输出吞进变量（plan §2 期望的 TRAP-SUPPRESSION-TRUTH 因此不回显）。
    # 改为直接写 stdout：不进入函数输出，用例语义与返回值不变。
    if (-not $Quiet) { foreach ($line in $lines) { [Console]::Out.WriteLine('[' + $label + '] ' + $line) } }
    return [pscustomobject]@{ exit = $exit; lines = $lines }
}

# ---- 1) 编译期契约：与产品源同编 ⇒ internal 可见 ⇒ 成功 ----
$cleanExe = Join-Path $full 'ProductWithContract.dll'
$cleanFlags = @('-nologo', '-codepage:65001', '-noconfig', '-nostdlib+', '-langversion:5', '-target:library', "-out:$cleanExe")
$cleanArguments = @($productSources + $contract) + $references
$clean = Compile-Response 'ProductWithContract' $cleanExe $cleanFlags $cleanArguments
$nice = $clean.log
$cleanCompileExit = $clean.exit
if (-not $Quiet) { $nice | Select-Object -First 3 | ForEach-Object { Write-Output ('[clean-compile] ' + $_) } }

# ---- 2) 负控①：把函数**改名**的变异体 ⇒ 编译期契约必须编不过 ----
$renamedDir = Join-Path $full 'src-renamed'
New-Item -ItemType Directory -Path $renamedDir -Force | Out-Null
foreach ($source in $productSources) { Copy-Item -LiteralPath $source -Destination (Join-Path $renamedDir (Split-Path -Leaf $source)) }
$renamedPath = Join-Path $renamedDir $trapFile
$renamedText = [IO.File]::ReadAllText($renamedPath)
$renamed = $renamedText.Replace('static bool TrapSuppressionAllowed(', 'static bool TrapSuppressionAllowedRenamed(')
[IO.File]::WriteAllText($renamedPath, $renamed, (New-Object Text.UTF8Encoding($true)))
$renamedSources = @(Get-ChildItem -LiteralPath $renamedDir -Filter '*.cs' -File | Sort-Object Name | ForEach-Object { $_.FullName })
$renamedCompile = Compile-Sources 'ProductWithContract.renamed.dll' $renamedSources

# ---- 3) 从**产品源逐字抽取**该函数体，编成最小 exe 跑真值表（不需要 Unity/BepInEx 宿主） ----
function Extract-Function([string]$text, [string]$name) {
    $head = 'internal static bool ' + $name + '(bool authorityWindowOpen, bool locallyResolvable)'
    $at = $text.IndexOf($head)
    if ($at -lt 0) { return $null }
    $open = $text.IndexOf('{', $at)
    if ($open -lt 0) { return $null }
    $depth = 0
    for ($i = $open; $i -lt $text.Length; $i++) {
        if ($text[$i] -eq '{') { $depth++ }
        elseif ($text[$i] -eq '}') {
            $depth--
            if ($depth -eq 0) { return $text.Substring($open, $i - $open + 1) }
        }
    }
    return $null
}
$productText = [IO.File]::ReadAllText($byName[$trapFile])
$body = Extract-Function $productText 'TrapSuppressionAllowed'
if ($null -eq $body) {
    Write-Output "TRAP-SUPPRESSION-TEST-FAIL could not extract TrapSuppressionAllowed from $trapFile (the function moved or was renamed; update this contract)"
    exit 1
}
$tableSource = @"
using System;
public static class TrapSuppressionExtracted
{
    // 逐字来自 ${trapFile}（测试时抽取，无第二份实现）：
    internal static bool TrapSuppressionAllowed(bool authorityWindowOpen, bool locallyResolvable)
$body
    private static int passed;
    private static int failed;
    private static void Case(string name, bool actual, bool expected)
    {
        bool ok = actual == expected;
        if (ok) passed++; else failed++;
        Console.WriteLine("TRAP-SUPPRESSION-TRUTH-CASE " + name + " expected=" + (expected ? "true" : "false")
            + " actual=" + (actual ? "true" : "false") + " " + (ok ? "OK" : "MISMATCH"));
    }
    public static int Main(string[] args)
    {
        Case("window-and-resolvable-allows-suppression", TrapSuppressionAllowed(true, true), true);
        Case("window-open-but-unresolvable-must-not-suppress", TrapSuppressionAllowed(true, false), false);
        Case("no-window-must-not-suppress-resolvable-shot", TrapSuppressionAllowed(false, true), false);
        Case("no-window-and-unresolvable-must-not-suppress", TrapSuppressionAllowed(false, false), false);
        Console.WriteLine("TRAP-SUPPRESSION-TRUTH passed=" + passed + " failed=" + failed);
        return failed == 0 ? 0 : 1;
    }
}
"@
$tablePath = Join-Path $full 'TrapSuppressionTruth.cs'
[IO.File]::WriteAllText($tablePath, $tableSource, (New-Object Text.UTF8Encoding($true)))
$coreRefs = @("-r:$managed\mscorlib.dll", "-r:$managed\System.dll")
$truthCompile = Compile-Standalone 'TrapSuppressionTruth.exe' @($tablePath) $coreRefs
$truthRun = $null
if ($truthCompile.exit -eq 0) { $truthRun = Run-Exe $truthCompile.exe 'truth' }

# ---- 4) 负控②：把产品函数体换成历史洞 ⇒ 真值表必须失败 ----
$holeDir = Join-Path $full 'src-hole'
New-Item -ItemType Directory -Path $holeDir -Force | Out-Null
foreach ($source in $productSources) { Copy-Item -LiteralPath $source -Destination (Join-Path $holeDir (Split-Path -Leaf $source)) }
$holePath = Join-Path $holeDir $trapFile
$holeText = [IO.File]::ReadAllText($holePath)
# 历史洞：窗口开着就当"可以抑制"，不管本端能不能解析这一发（`(true,false) => true`）。
$holeBody = "{`r`n            return authorityWindowOpen; // 历史洞（负控注入）`r`n        }"
$holeHead = 'internal static bool TrapSuppressionAllowed(bool authorityWindowOpen, bool locallyResolvable)'
$holeHeadAt = $holeText.IndexOf($holeHead)
$holeBodyAt = if ($holeHeadAt -ge 0) { $holeText.IndexOf($body, $holeHeadAt) } else { -1 }
$holeText2 = if ($holeBodyAt -ge 0) {
    $holeText.Substring(0, $holeBodyAt) + $holeBody + $holeText.Substring($holeBodyAt + $body.Length)
} else { $holeText }
$holeInjected = ($holeText2 -ne $holeText)
[IO.File]::WriteAllText($holePath, $holeText2, (New-Object Text.UTF8Encoding($true)))
$holeTable = $tableSource.Replace($body, $holeBody)
$holeTablePath = Join-Path $full 'TrapSuppressionTruth.hole.cs'
[IO.File]::WriteAllText($holeTablePath, $holeTable, (New-Object Text.UTF8Encoding($true)))
$holeCompile = Compile-Standalone 'TrapSuppressionTruth.hole.exe' @($holeTablePath) $coreRefs
$holeRun = $null
if ($holeCompile.exit -eq 0) { $holeRun = Run-Exe $holeCompile.exe 'hole' }

$accounting = New-Object System.Collections.Generic.List[string]
# ---- 5) 说明"为什么不在进程内跑真契约"：把实测到的宿主依赖写成记账行（不是通过，也不是产品缺陷） ----
$hostProbe = Compile-Sources 'ProductWithContract.hostprobe.exe' $productSources
$hostNote = 'compile-only (in-process execution of the plugin type needs the Unity/BepInEx host: HarmonyLib.AccessTools -> MonoMod type initializer)'
$accounting.Add('TrapSuppressionAllowed in-process run unavailable offline: ' + $hostNote)

$passed = 0
$failed = 0
function Check([string]$name, [bool]$ok, [string]$detail) {
    if ($ok) { $script:passed++; Write-Output ('TRAP-SUPPRESSION-TEST-CASE ' + $name + ' OK') }
    else { $script:failed++; Write-Output ('TRAP-SUPPRESSION-TEST-CASE ' + $name + ' MISMATCH :: ' + $detail) }
}
Check 'compile-time-contract-compiles' ($cleanCompileExit -eq 0) ('exit=' + $cleanCompileExit + ' ' + (($nice | Select-Object -First 3) -join ' / '))
Check 'renamed-function-breaks-the-contract' ($renamedCompile.exit -ne 0) ('the contract compiled although the product function was renamed: ' + (($renamedCompile.log | Select-Object -First 3) -join ' / '))
Check 'truth-table-extracted-and-compiled' ($truthCompile.exit -eq 0) ('exit=' + $truthCompile.exit + ' ' + (($truthCompile.log | Select-Object -First 3) -join ' / '))
Check 'truth-table-passes-on-real-body' ($null -ne $truthRun -and $truthRun.exit -eq 0 -and (@($truthRun.lines | Where-Object { $_ -like 'TRAP-SUPPRESSION-TRUTH-CASE*' }).Count -ge 3)) ('run=' + (($truthRun.lines) -join ' / '))
Check 'truth-table-window-and-resolvable' ((@($truthRun.lines | Where-Object { $_ -like '*-CASE window-and-resolvable-allows-suppression*OK*' }).Count) -eq 1) 'the (true,true)=>true case did not pass'
Check 'truth-table-rejects-window-without-resolvable' ((@($truthRun.lines | Where-Object { $_ -like '*-CASE window-open-but-unresolvable-must-not-suppress*OK*' }).Count) -eq 1) 'the (true,false)=>false case did not pass'
Check 'truth-table-rejects-foreign-shot' ((@($truthRun.lines | Where-Object { $_ -like '*-CASE no-window-must-not-suppress-resolvable-shot*OK*' }).Count) -eq 1) 'the (false,true)=>false case did not pass'
Check 'hole-mutant-was-injected' $holeInjected 'the historical hole could not be re-injected (the function body text changed; update this control)'
Check 'hole-mutant-reds-the-truth-table' ($null -ne $holeRun -and $holeRun.exit -eq 1 -and (@($holeRun.lines | Where-Object { $_ -like '*-CASE window-open-but-unresolvable-must-not-suppress*MISMATCH*' }).Count) -eq 1) ('run=' + (($holeRun.lines) -join ' / '))
Check 'hole-mutant-keeps-the-true-case-passing' ((@($holeRun.lines | Where-Object { $_ -like '*-CASE window-and-resolvable-allows-suppression*OK*' }).Count) -eq 1) 'the mutation broke more than the hole case'

$accountingPath = Join-Path $full 'gate-accounting.tsv'
$lines = New-Object System.Collections.Generic.List[string]
$lines.Add("run`tkind`tsource`treading")
foreach ($reading in $accounting) { $lines.Add(($full + "`treported`ttrap-suppression-contract`t" + ($reading -replace "[\r\n\t]", ' '))) }
[IO.File]::WriteAllLines($accountingPath, $lines)
Write-Output ('TRAP-SUPPRESSION-ACCOUNTING file=' + $accountingPath + ' rows=' + $accounting.Count)
Write-Output ('TRAP-SUPPRESSION-TEST dir=' + $full)
Write-Output ('TRAP-SUPPRESSION-TEST ' + $passed + ' cases OK, ' + $failed + ' mismatched')
if ($failed -ne 0) { exit 1 }
exit 0
