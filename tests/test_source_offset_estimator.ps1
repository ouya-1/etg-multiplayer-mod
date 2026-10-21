#requires -Version 7.0
# #267 F0e：standalone 离线夹具（只编 src/EtgMultiplayerProjectileMotion.cs，Unity-free，仅 System）。
#   绿态：默认编译（E0-E9 + F1/F2 共 14 用例，期望 0 failures）。
#   红态：-PreFix（/define:PRE_FIX，只编 E0-E6 旧公开面用例；对 main d704767 未修复源码期望
#         E0+E3a+E3b 三条行为性 FAIL：E0 负 age 被 -1f 门拒、E3a 负下边界（-300）同拒、
#         E3b 旧实现无 +300 上界而接受 +300.01；status=EXPECTED_RED）。
# -SourceRoot：包含 src/EtgMultiplayerProjectileMotion.cs 的根（默认本仓库根；红态可指向 main 工作树）。
# 输出必须是 build/ 下新的子目录；编译/运行前后复核输入 SHA256。
param(
    [Parameter(Mandatory)][string]$Out,
    [string]$SourceRoot = "",
    [switch]$PreFix
)
$ErrorActionPreference = "Stop"
if ($PSVersionTable.PSVersion.Major -lt 7) { throw "PowerShell 7 required." }
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceRoot) { $SourceRoot = $project }
$SourceRoot = (Resolve-Path -LiteralPath $SourceRoot).Path
$Out = [IO.Path]::GetFullPath($Out)
$buildRoot = Join-Path $project "build"
if (-not $Out.StartsWith($buildRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Output must be a fresh build child: $Out"
}
if (Test-Path -LiteralPath $Out) { throw "Refusing to overwrite existing output: $Out" }
$null = New-Item -ItemType Directory -Path $Out

$motion = Join-Path $SourceRoot "src/EtgMultiplayerProjectileMotion.cs"
$fixture = Join-Path $project "tests/SourceOffsetEstimatorTests.cs"
$csc = Join-Path $env:WINDIR "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
foreach ($path in @($motion, $fixture, $csc)) {
    if (-not (Test-Path -LiteralPath $path)) { throw "Missing input: $path" }
}
$manifest = @(foreach ($path in @($motion, $fixture, $PSCommandPath, $csc)) {
    [ordered]@{ path = $path; sha256 = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
})
$manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out "inputs.json") -Encoding utf8NoBOM

$greenCases = @("F0E-E0-negative-age-seeds", "F0E-E1-positive-small-age", "F0E-E2-positive-large-age",
    "F0E-E3a-lower-bound", "F0E-E3b-upper-bound", "F0E-E4-nonfinite", "F0E-E5-seed-window",
    "F0E-E6-reset", "F0E-E4b-nan-never-falls-back", "F0E-E7-fallback-after-attempts",
    "F0E-E8-mixed-min", "F0E-E9-diag-snapshot", "F0E-F1-freeze-advance", "F0E-F2-freeze-ratio")
$redCases = @("F0E-E0-negative-age-seeds", "F0E-E1-positive-small-age", "F0E-E2-positive-large-age",
    "F0E-E3a-lower-bound", "F0E-E3b-upper-bound", "F0E-E4-nonfinite", "F0E-E5-seed-window", "F0E-E6-reset")
$expected = $greenCases
if ($PreFix) { $expected = $redCases }
$expectedRedFailures = @("F0E-E0-negative-age-seeds", "F0E-E3a-lower-bound", "F0E-E3b-upper-bound")

$result = [ordered]@{ schema = 1; status = "INCOMPLETE"; offline = "FAIL"; preFix = [bool]$PreFix
    sourceRoot = $SourceRoot; motionSource = $motion; checks = 0; failures = @(); expectedFailures = @()
    cases = @(); nativeUnityExecution = $false; harmonyExecution = $false
    boundary = "Compiles only src/EtgMultiplayerProjectileMotion.cs (Unity-free, System only) with the fixture; no plugin partial class, no Unity, no network."
    invocation = [ordered]@{ command = $MyInvocation.Line; cwd = $PWD.Path }
    powerShell = $PSVersionTable.PSVersion.ToString() }
try {
    $exe = Join-Path $Out "SourceOffsetEstimatorTests.exe"
    $compileArgs = @("-nologo", "-noconfig", "-utf8output", "-langversion:5", "-target:exe",
        "-main:EtgMultiplayer.SourceOffsetEstimatorTests", "-out:$exe", $motion, $fixture)
    if ($PreFix) { $compileArgs += "-define:PRE_FIX" }
    $compileLog = @(& $csc @compileArgs 2>&1 | ForEach-Object { "$_" })
    $compileLog | Set-Content -LiteralPath (Join-Path $Out "compile.log") -Encoding utf8NoBOM
    $result.compilerExit = $LASTEXITCODE
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed" }
    $runLog = @(& $exe 2>&1 | ForEach-Object { "$_" })
    $testExit = $LASTEXITCODE
    $runLog | Set-Content -LiteralPath (Join-Path $Out "run.log") -Encoding utf8NoBOM
    $result.testExit = $testExit
    $result.checks = @($runLog | Where-Object { $_ -match "^(PASS|FAIL) " }).Count
    $result.failures = @($runLog | Where-Object { $_ -match "^FAIL " } | ForEach-Object { ($_ -split " ")[1] })
    $summary = @($runLog | Where-Object { $_ -match "^SOURCE-OFFSET-ESTIMATOR checks=" })
    if ($summary.Count -ne 1) { throw "Test did not finish" }
    $result.summary = $summary[0]
    foreach ($id in $expected) {
        $line = @($runLog | Where-Object { $_ -match ("^(PASS|FAIL) " + [regex]::Escape($id) + "$") })
        $status = "FAIL"
        if ($line.Count -eq 1 -and $line[0].StartsWith("PASS")) { $status = "PASS" }
        $result.cases += [ordered]@{ id = $id; status = $status }
    }
    if ($result.checks -ne $expected.Count) { throw "Unexpected case count: $($result.checks)" }
    if ($PreFix) {
        $result.expectedFailures = $expectedRedFailures
        $actual = @($result.failures | Sort-Object)
        $wanted = @($expectedRedFailures | Sort-Object)
        $match = $actual.Count -eq $wanted.Count
        if ($match) { for ($i = 0; $i -lt $wanted.Count; $i++) { if ($actual[$i] -ne $wanted[$i]) { $match = $false } } }
        if (-not $match) { throw ("Unexpected red failure set: " + ($actual -join ",")) }
        $result.offline = "EXPECTED_RED"
        $result.status = "COMPLETE"
    } else {
        $result.offline = "FAIL"
        if ($testExit -eq 0 -and $result.failures.Count -eq 0) { $result.offline = "PASS" }
        $result.status = "COMPLETE"
    }
    $result.uncovered = @(
        [ordered]@{ id = "F0E-HANDLER-DRIFT"; status = "UNCOVERED"; reason = "E0 的 drift 为手工计算，不经过真实 0x30/0x77 drift 门与队列延迟 ⇒ 该门由 native run（N1/N2）覆盖，离线不冒充" }
        [ordered]@{ id = "F0E-PRODUCT-WIRING"; status = "UNCOVERED"; reason = "0x30/0x77 收包接线、[source-clock] diag 行与逐帧冻结判据属 native 门（N1/N2/N3），离线夹具不冒充" }
    )
    if ($PreFix) {
        $result.preFixUncovered = @(
            [ordered]@{ id = "F0E-E4b-nan-never-falls-back"; status = "UNCOVERED"; reason = "新 API 用例，PRE_FIX 不编译" }
            [ordered]@{ id = "F0E-E7-fallback-after-attempts"; status = "UNCOVERED"; reason = "新 API 用例，PRE_FIX 不编译" }
            [ordered]@{ id = "F0E-E8-mixed-min"; status = "UNCOVERED"; reason = "旧实现拒负包会 FAIL，故 PRE_FIX 不编译" }
            [ordered]@{ id = "F0E-E9-diag-snapshot"; status = "UNCOVERED"; reason = "新 API 用例，PRE_FIX 不编译" }
            [ordered]@{ id = "F0E-F1-freeze-advance"; status = "UNCOVERED"; reason = "新 API 用例，PRE_FIX 不编译" }
            [ordered]@{ id = "F0E-F2-freeze-ratio"; status = "UNCOVERED"; reason = "新 API 用例，PRE_FIX 不编译" }
        )
    }
} catch {
    $result.status = "ERROR"
    $result.offline = "FAIL"
    $result.error = $_.Exception.Message
    Write-Host ("SOURCE-OFFSET-ESTIMATOR ERROR " + $_.Exception.Message)
}
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out "result.json") -Encoding utf8NoBOM
Write-Host ("SOURCE-OFFSET-ESTIMATOR " + $result.status + " offline=" + $result.offline + " preFix=" + $result.preFix + " checks=" + $result.checks + " failures=" + $result.failures.Count + " out=" + $Out)
# 绿态 FAIL / 红态不匹配都按失败退出；EXPECTED_RED 是红态回执成功（Plan §5.1）
if ($result.status -ne "COMPLETE") { exit 1 }
if ($result.offline -eq "EXPECTED_RED") { exit 0 }
if ($result.offline -ne "PASS") { exit 1 }
exit 0
