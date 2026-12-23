param(
    # 四端 run 目录（`build/four-player/<runId>`）。这是**唯一**的输入：它只读产物，不碰游戏、不起进程。
    [Parameter(Mandatory = $true)][string]$Run,
    [string]$Scenario = '',
    [string[]]$Roles = @('A', 'B', 'C', 'D'),
    # 该场景里被故意重启/换进程的角色（host-resume/reconnect）：它们没有 RESULT 行是正常的。
    [string[]]$SkipRole = @(),
    # lifecycle/deaths/wipe 要求四端都写出产品状态行。
    [switch]$RequireEveryRole,
    # 逐端卡顿摘要脚本；在"产品汇总"与"最终裁决"之间调用，保持既有输出顺序。
    [string]$StutterScript = '',
    # 运行路径里门的原文已经逐字打印过（且写进了 gate-failures.tsv）⇒ 不重复打第二遍；离线重放时不要它。
    [switch]$QuietGateDetail
)
# ============================================================================================
# 四端 run 的**汇总与最终裁决**（第 12 轮从 run_four_player.ps1 内联块里抽出来）。
#
# 为什么抽出来：第 12 轮实测发现，任何一个**档位门**（shots/twins/bosscase…）抛错都会让脚本在
# "逐端产品汇总 + FOUR-PLAYER-FAIL"之前中断，于是红跑既没有汇总行也没有 FAIL 行（用户上轮已裁定
# "角色级失败只记录、跑到逐端产品汇总之后才 throw"）。现在：
#   * 门的失败由 runner 写进 `<run>/gate-failures.tsv`（失败**同时**照常打印在 stdout）；
#   * 本脚本读产物（产品账目、逐端 RESULT、门失败）后，**先打印汇总、再打印最终裁决**，永不中途中断。
# 这样它既是运行路径的一部分，也能在事后/离线对任意 run 目录重放（tests/test_four_player_verdict.ps1）。
$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $Run)) { throw "four_player_verdict: run directory not found: $Run" }

# ---- 逐端产品账目（lifecycle-<role>.tsv；缺失的端 = 该端没有产品读数）----
$productRows = @()
foreach ($role in $Roles) {
    if ($SkipRole -contains $role) { continue }
    $statePath = Join-Path $Run "$role\lifecycle-$role.tsv"
    if (-not (Test-Path -LiteralPath $statePath)) { continue }
    $state = @(Import-Csv -LiteralPath $statePath -Delimiter "`t")[0]
    $productRows += [pscustomobject]@{
        role = $role; checks = [int]$state.productChecks; failures = [int]$state.productFailures
    }
}
foreach ($row in $productRows) {
    $verdict = if ($row.failures -eq 0) { 'PASS' } else { 'FAIL' }
    Write-Output ("$($row.role) product=$verdict checks=$($row.checks) failures=$($row.failures)")
}
$productChecks = 0
$productFailures = 0
if ($productRows.Count -gt 0) {
    $productChecks = ($productRows | Measure-Object -Property checks -Sum).Sum
    $productFailures = ($productRows | Measure-Object -Property failures -Sum).Sum
    Write-Output "FOUR-PLAYER-PRODUCT-SUMMARY checks=$productChecks failures=$productFailures"
}
$missingRoles = @()
if ($RequireEveryRole) {
    $missingRoles = @($Roles | Where-Object { $SkipRole -notcontains $_ -and $productRows.role -notcontains $_ })
    if ($missingRoles.Count -gt 0) {
        Write-Output ("FOUR-PLAYER-PRODUCT-MISSING " + ($missingRoles -join ',') + " wrote no lifecycle state row, so the " `
            + 'product accounting is unmeasured on those ends.')
    }
}

# ---- 逐端 RESULT（夹具自己的断言账目）----
$roleFailures = @()
foreach ($role in $Roles) {
    if ($SkipRole -contains $role) { continue }
    $path = Join-Path $Run "$role\result.log"
    $lines = if (Test-Path -LiteralPath $path) { Get-Content -LiteralPath $path -Encoding UTF8 } else { @() }
    $resultLine = @($lines | Where-Object { $_ -match '^RESULT: \d+/\d+ passed; failures=\d+$' } | Select-Object -Last 1)
    if ($resultLine.Count -eq 0) {
        $tail = if ($lines.Count -gt 0) { [string]$lines[$lines.Count - 1] } else { '' }
        if ($tail -eq '' -and -not (Test-Path -LiteralPath $path)) { continue }
        $roleFailures += [pscustomobject]@{ role = $role; reading = "no RESULT line; last=$tail" }
        continue
    }
    if ($resultLine[0] -notmatch '^RESULT: \d+/\d+ passed; failures=0$') {
        $roleFailures += [pscustomobject]@{ role = $role; reading = [string]$resultLine[0] }
    }
}
foreach ($failure in $roleFailures) {
    Write-Output ("FOUR-PLAYER-ROLE-FAIL " + $failure.role + " " + $failure.reading)
}

# ---- 档位门失败（runner 在抛错的同时写下的那一份）----
$gateFailures = @()
$gatePath = Join-Path $Run 'gate-failures.tsv'
if (Test-Path -LiteralPath $gatePath) {
    foreach ($gate in @(Import-Csv -LiteralPath $gatePath -Delimiter "`t")) {
        if ([string]::IsNullOrWhiteSpace([string]$gate.message)) { continue }
        $gateFailures += [pscustomobject]@{ kind = [string]$gate.kind; message = [string]$gate.message }
    }
}
if (-not $QuietGateDetail) {
    foreach ($gate in $gateFailures) {
        Write-Output ("FOUR-PLAYER-GATE-FAIL " + $gate.kind + " :: " + $gate.message)
    }
}
elseif ($gateFailures.Count -gt 0) {
    Write-Output ("FOUR-PLAYER-GATE-FAIL (detail printed when the gate red; " + $gateFailures.Count + " recorded in gate-failures.tsv: " + (($gateFailures | ForEach-Object { $_.kind }) -join ', ') + ")")
}

# ---- 卡顿摘要（独立脚本，读四端 player.log 的 FRAME-STATS）：排在汇总与最终裁决之间 ----
if ($StutterScript -ne '' -and (Test-Path -LiteralPath $StutterScript)) {
    & $StutterScript -Run $Run | ForEach-Object { Write-Output $_ }
}

# ---- 最终裁决（**最后**才打印，所以红跑也一定有前面的汇总行）----
$verdictFailures = @()
if ($productFailures -gt 0) { $verdictFailures += ("product-failures=" + $productFailures) }
if ($missingRoles.Count -gt 0) { $verdictFailures += ("product-missing=" + ($missingRoles -join ',')) }
if ($roleFailures.Count -gt 0) { $verdictFailures += ("roles=" + $roleFailures.Count + " (" + (($roleFailures | ForEach-Object { $_.role + ' ' + $_.reading }) -join '; ') + ")") }
if ($gateFailures.Count -gt 0) { $verdictFailures += ("gates=" + $gateFailures.Count + " (" + (($gateFailures | ForEach-Object { $_.kind }) -join ', ') + ")") }
if ($verdictFailures.Count -gt 0) {
    Write-Output ("FOUR-PLAYER-FAIL " + ($verdictFailures -join ' ') + " run=" + $Run)
    exit 1
}
Write-Output "FOUR-PLAYER-PASS $Run"
exit 0
