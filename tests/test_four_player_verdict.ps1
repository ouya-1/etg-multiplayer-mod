# 离线反例（第 12 轮）：`tests/four_player_verdict.ps1` —— 四端 run 的"汇总 + 最终裁决"。
#
# 为什么需要它：用户实测红跑时 `SHOTS-CLASS-REPLAY` / `FOUR-PLAYER-PRODUCT-SUMMARY` / `FOUR-PLAYER-FAIL`
# 三行都没出现（某个档位门抛错直接中断了脚本）。裁定是"失败只记录，跑到逐端产品汇总之后再判红"，所以
# 这里用**合成产物**构造必红的 shots run，断言：
#   * 汇总行一定在 FAIL 行**之前**打印（顺序断言，不是只看存在）；
#   * 角色级失败、档位门失败、产品失败三类各自都能判红且都带上原因；
#   * 卡顿摘要脚本的调用位置在"汇总"与"最终裁决"之间（runner 依赖这个顺序）。
$ErrorActionPreference = 'Stop'
$pass = 0
$fail = 0
$dir = Join-Path $PSScriptRoot ('..\build\next-round\verdict-test-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$root = [IO.Path]::GetFullPath($dir)
$allowed = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\build\next-round')) + [IO.Path]::DirectorySeparatorChar
if (-not $root.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'test output must be under build/next-round' }

$script = Join-Path $PSScriptRoot 'four_player_verdict.ps1'
function New-RunDir([string]$name) {
    $path = Join-Path $root $name
    New-Item -ItemType Directory -Path $path -Force | Out-Null
    return $path
}
function Set-RoleState([string]$run, [string]$role, [int]$checks, [int]$failures, [int]$resultFailures) {
    New-Item -ItemType Directory -Path (Join-Path $run $role) -Force | Out-Null
    $state = "productChecks`tproductFailures`n$checks`t$failures`n"
    [IO.File]::WriteAllText((Join-Path $run "$role\lifecycle-$role.tsv"), $state, (New-Object Text.UTF8Encoding($false)))
    $line = "RESULT: $($checks + $resultFailures)/$($checks + $resultFailures) passed; failures=$resultFailures"
    [IO.File]::WriteAllText((Join-Path $run "$role\result.log"), ("log line`n" + $line + "`n"), (New-Object Text.UTF8Encoding($false)))
}
function Set-GateFailure([string]$run, [string]$kind, [string]$message) {
    $body = "run`tkind`tsource`tmessage`n$run`t$kind`tshots`t$message`n"
    [IO.File]::WriteAllText((Join-Path $run 'gate-failures.tsv'), $body, (New-Object Text.UTF8Encoding($false)))
}
function Invoke-Verdict([string]$run, [string[]]$extra = @()) {
    $arguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $script, '-Run', $run) + $extra
    $output = & powershell @arguments 2>&1 | ForEach-Object { [string]$_ }
    return [pscustomobject]@{ exit = $LASTEXITCODE; lines = $output }
}
function Check([string]$name, [bool]$ok, [string]$detail) {
    if ($ok) { $script:pass++; Write-Output ("FOUR_PLAYER_VERDICT_TEST-CASE $name OK") }
    else { $script:fail++; Write-Output ("FOUR_PLAYER_VERDICT_TEST-CASE $name MISMATCH :: $detail") }
}
function Index-Of([string[]]$lines, [string]$pattern) {
    for ($i = 0; $i -lt $lines.Count; $i++) { if ($lines[$i] -match $pattern) { return $i } }
    return -1
}

# ---- case green: all four ends healthy ----
$run = New-RunDir 'green'
foreach ($role in @('A', 'B', 'C', 'D')) { Set-RoleState $run $role 30 0 0 }
$r = Invoke-Verdict $run
$summaryAt = Index-Of $r.lines 'FOUR-PLAYER-PRODUCT-SUMMARY checks=120 failures=0'
$passAt = Index-Of $r.lines 'FOUR-PLAYER-PASS'
Check 'green-exit-0' ($r.exit -eq 0) ("exit=" + $r.exit + " out=" + ($r.lines -join ' / '))
Check 'green-summary' ($summaryAt -ge 0) ('summary line missing: ' + ($r.lines -join ' / '))
Check 'green-pass-after-summary' ($passAt -gt $summaryAt) ('summaryAt=' + $summaryAt + ' passAt=' + $passAt)
Check 'green-no-fail' ((Index-Of $r.lines 'FOUR-PLAYER-FAIL') -lt 0) 'FAIL line printed on a green run'

# ---- case role-red: a fixture RESULT line with failures -> red, but the summary MUST come first ----
$run = New-RunDir 'role-red'
foreach ($role in @('A', 'B', 'C', 'D')) { Set-RoleState $run $role 30 0 0 }
Set-RoleState $run 'B' 30 0 4
$r = Invoke-Verdict $run
$summaryAt = Index-Of $r.lines 'FOUR-PLAYER-PRODUCT-SUMMARY checks=120 failures=0'
$roleFailAt = Index-Of $r.lines 'FOUR-PLAYER-ROLE-FAIL B RESULT: 34/34 passed; failures=4'
$failAt = Index-Of $r.lines 'FOUR-PLAYER-FAIL .*roles=1'
Check 'role-red-exit-1' ($r.exit -eq 1) ("exit=" + $r.exit)
Check 'role-red-role-line' ($roleFailAt -ge 0) ('role fail line missing: ' + ($r.lines -join ' / '))
Check 'role-red-summary-before-fail' ($summaryAt -ge 0 -and $failAt -gt $summaryAt) ('summaryAt=' + $summaryAt + ' failAt=' + $failAt)
Check 'role-red-role-line-before-fail' ($roleFailAt -lt $failAt) ('roleFailAt=' + $roleFailAt + ' failAt=' + $failAt)

# ---- case gate-red: the shots gate failure the runner records (this is the user's actual red shape) ----
$run = New-RunDir 'gate-red'
foreach ($role in @('A', 'B', 'C', 'D')) { Set-RoleState $run $role 30 0 0 }
Set-GateFailure $run 'SHOTS-CLASS-FAIL' 'SHOTS-CLASS-FAIL stage=3 slot=2 entry=secondary:in-flight gun=38 name=Sawed-Off route=class-target class=secondary frames=41 rply=0 seen from D is RED(stale-replica) (shared=1 moving=0 move=class lit=0 changed=0 mesh=0 from=none@0x0-no-visual-at-measure samples=19 observedMs=980 onScreen=1 renderer=0).'
$r = Invoke-Verdict $run
$summaryAt = Index-Of $r.lines 'FOUR-PLAYER-PRODUCT-SUMMARY checks=120 failures=0'
$gateAt = Index-Of $r.lines 'FOUR-PLAYER-GATE-FAIL SHOTS-CLASS-FAIL'
$failAt = Index-Of $r.lines 'FOUR-PLAYER-FAIL .*gates=1'
Check 'gate-red-exit-1' ($r.exit -eq 1) ("exit=" + $r.exit)
Check 'gate-red-named' ($gateAt -ge 0 -and $r.lines[$gateAt] -like '*stale-replica*') ('gate line: ' + ($r.lines -join ' / '))
Check 'gate-red-summary-before-fail' ($summaryAt -ge 0 -and $failAt -gt $summaryAt) ('summaryAt=' + $summaryAt + ' failAt=' + $failAt)

# ---- case gate-quiet: the run path passes -QuietGateDetail (the detail already streamed when it failed) ----
$run = New-RunDir 'gate-quiet'
foreach ($role in @('A', 'B', 'C', 'D')) { Set-RoleState $run $role 30 0 0 }
Set-GateFailure $run 'SHOTS-CLASS-FAIL' 'SHOTS-CLASS-FAIL stage=1 slot=0 entry=primary gun=21 name=BSG route=class-target class=charge frames=40 rply=0 seen from C is RED(dim-replica) …'
$r = Invoke-Verdict $run @('-QuietGateDetail')
$summaryAt = Index-Of $r.lines 'FOUR-PLAYER-PRODUCT-SUMMARY checks=120 failures=0'
$failAt = Index-Of $r.lines 'FOUR-PLAYER-FAIL .*gates=1'
Check 'gate-quiet-exit-1' ($r.exit -eq 1) ("exit=" + $r.exit)
Check 'gate-quiet-no-detail' ((Index-Of $r.lines 'FOUR-PLAYER-GATE-FAIL SHOTS-CLASS-FAIL ::') -lt 0) 'detail printed despite -QuietGateDetail'
Check 'gate-quiet-counted' ((Index-Of $r.lines 'FOUR-PLAYER-GATE-FAIL \(detail printed') -ge 0) ('count line missing: ' + ($r.lines -join ' / '))
Check 'gate-quiet-summary-before-fail' ($summaryAt -ge 0 -and $failAt -gt $summaryAt) ('summaryAt=' + $summaryAt + ' failAt=' + $failAt)

# ---- case product-red: a per-end CheckProduct failure is red (it used to be invisible outside result.log) ----
$run = New-RunDir 'product-red'
foreach ($role in @('A', 'B', 'C', 'D')) { Set-RoleState $run $role 30 0 0 }
Set-RoleState $run 'D' 30 2 0
$r = Invoke-Verdict $run
$summaryAt = Index-Of $r.lines 'FOUR-PLAYER-PRODUCT-SUMMARY checks=120 failures=2'
$failAt = Index-Of $r.lines 'FOUR-PLAYER-FAIL .*product-failures=2'
Check 'product-red-exit-1' ($r.exit -eq 1) ("exit=" + $r.exit)
Check 'product-red-per-role' ((Index-Of $r.lines 'D product=FAIL checks=30 failures=2') -ge 0) ('per-role line missing: ' + ($r.lines -join ' / '))
Check 'product-red-summary-before-fail' ($summaryAt -ge 0 -and $failAt -gt $summaryAt) ('summaryAt=' + $summaryAt + ' failAt=' + $failAt)

# ---- case product-missing: -RequireEveryRole (lifecycle/deaths/wipe) ----
$run = New-RunDir 'product-missing'
foreach ($role in @('A', 'B', 'C')) { Set-RoleState $run $role 30 0 0 }
$r = Invoke-Verdict $run @('-RequireEveryRole')
$missingAt = Index-Of $r.lines 'FOUR-PLAYER-PRODUCT-MISSING D'
Check 'product-missing-exit-1' ($r.exit -eq 1) ("exit=" + $r.exit)
Check 'product-missing-named' ($missingAt -ge 0) ('missing line absent: ' + ($r.lines -join ' / '))

# ---- case no-result: a result.log without a RESULT line is a role failure, not a silent pass ----
$run = New-RunDir 'no-result'
foreach ($role in @('A', 'B', 'C', 'D')) { Set-RoleState $run $role 30 0 0 }
[IO.File]::WriteAllText((Join-Path $run 'C\result.log'), "log line`ntimeout: the alternate boss dies on every end connections=0 remotes=0 ghosts=0`n", (New-Object Text.UTF8Encoding($false)))
$r = Invoke-Verdict $run
$roleFailAt = Index-Of $r.lines 'FOUR-PLAYER-ROLE-FAIL C no RESULT line; last=timeout:'
Check 'no-result-exit-1' ($r.exit -eq 1) ("exit=" + $r.exit)
Check 'no-result-named' ($roleFailAt -ge 0) ('role fail line absent: ' + ($r.lines -join ' / '))

# ---- case stutter-order: the stutter summary must sit between the product summary and the verdict ----
$run = New-RunDir 'stutter-order'
foreach ($role in @('A', 'B', 'C', 'D')) { Set-RoleState $run $role 30 0 3 }
$stub = Join-Path $root 'stutter-stub.ps1'
[IO.File]::WriteAllText($stub, "param([string]`$Run)`nWrite-Output 'STUTTER-STUB reached'`n", (New-Object Text.UTF8Encoding($false)))
$r = Invoke-Verdict $run @('-StutterScript', $stub)
$summaryAt = Index-Of $r.lines 'FOUR-PLAYER-PRODUCT-SUMMARY'
$stubAt = Index-Of $r.lines 'STUTTER-STUB reached'
$failAt = Index-Of $r.lines 'FOUR-PLAYER-FAIL .*roles=4'
Check 'stutter-order-exit-1' ($r.exit -eq 1) ("exit=" + $r.exit)
Check 'stutter-between-summary-and-verdict' ($summaryAt -ge 0 -and $stubAt -gt $summaryAt -and $failAt -gt $stubAt) ('summaryAt=' + $summaryAt + ' stubAt=' + $stubAt + ' failAt=' + $failAt)

Write-Output ("FOUR_PLAYER_VERDICT_TEST dir=" + $root)
Write-Output ("FOUR_PLAYER_VERDICT_TEST " + $pass + " cases OK, " + $fail + " mismatched")
exit ($(if ($fail -eq 0) { 0 } else { 1 }))
