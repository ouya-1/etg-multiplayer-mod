#Requires -Version 7.0
# PREREG 7.26/7.27 离线门：SelectBossRoom 入口钩子（arm 必须早于 select 是结构保证）+ route.json seedBaseline 声明。
# 结构断言 + 参数化变异负控（删一行 ⇒ 同一个断言必红）+ 计划层取值域负控（改成 pin ⇒ 必红）。
param([string]$RepoRoot = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
$entry = Join-Path $RepoRoot 'tests/RealPlayBossRoomEntry.cs'
$fixture = Join-Path $RepoRoot 'tests/RealPlayBossPresentationFixture.cs'
$planScript = Join-Path $RepoRoot 'tests/ProbeBossRoutePlan.ps1'
$fixtureDir = Join-Path $RepoRoot 'tests/fixtures/boss-presentation-bulletking-room'
$build = Join-Path $RepoRoot 'build'
. $planScript
$checks = [Collections.Generic.List[object]]::new()
function Check([string]$Name,[bool]$Ok,[string]$Detail = '') { $checks.Add([pscustomobject]@{name=$Name;ok=$Ok;detail=$Detail}) }
$entryText = Get-Content -LiteralPath $entry -Raw
$fixtureText = Get-Content -LiteralPath $fixture -Raw

# ---- 结构：钩子存在、前缀写 pin、收据带 armedBeforeSelect（R6：断言必须自证输入）----
Check 'hook class present' ($entryText -match 'public static class BossRoomPinSelectHook') ''
Check 'hook patches SelectBossRoom via AccessTools' ($entryText -match 'AccessTools\.Method\(typeof\(BossManager\), "SelectBossRoom"\)') ''
Check 'hook prefix writes PriorFloorSelectedBossRoom (arm<select structural)' ($entryText -match '(?s)private static void Prefix\(\).*?BossManager\.PriorFloorSelectedBossRoom = Room;') ''
Check 'hook counts selects (denominator)' ($entryText -match '(?s)private static void Prefix\(\).*?Selects\+\+;') ''
Check 'hook records firstSelectArmed before Room null early-return' ($entryText -match '(?s)Selects\+\+;.*?if \(Selects == 1\) FirstSelectArmed = Room != null;.*?if \(Room == null\) return;') ''
Check 'hook receipt reports firstSelectArmed (not armedBeforeSelect)' (($entryText -match 'firstSelectArmed=') -and ($entryText -notmatch 'armedBeforeSelect=')) ''
Check 'hook exposes Reset and clears counters' ($entryText -match '(?s)public static void Reset\(\).*?Selects = 0;.*?FirstSelectArmed = false;') ''
Check 'hook receipt separates selectFloor from targetFloor' (($entryText -match 'selectFloor=') -and ($entryText -match 'targetFloor=')) ''
Check 'fixture arms hook after resolve' ($fixtureText -match 'BossRoomPinSelectHook\.Arm\(pinned\);') ''
Check 'fixture requires hook ran (pin-never-select)' ($fixtureText -match 'INVALID\(fixture:pin-never-select\)') ''
Check 'fixture guard keys on Selects<=0 || !FirstSelectArmed' ($fixtureText -match 'if \(BossRoomPinSelectHook\.Selects <= 0 \|\| !BossRoomPinSelectHook\.FirstSelectArmed\)') ''
Check 'fixture sets TargetFloor for the receipt' ($fixtureText -match 'BossRoomPinSelectHook\.TargetFloor = BossFixtureTargetFloor;') ''
Check 'fixture disarms hook after audit' ($fixtureText -match 'BossRoomPinSelectHook\.Disarm\(\);') ''
Check 'fixture logs hook receipt' ($fixtureText -match '"pin hook " \+ BossRoomPinSelectHook\.Receipt\(\)') ''

# ---- 计划层：route.json 声明 seedBaseline，取值域内；负控改成 pin 必须红 ----
$planChecks = @()
foreach ($case in @(
    @{ name = 'declared unknown adopted'; value = 'unknown'; expect = 'ok' },
    @{ name = 'declared pin rejected'; value = 'pin'; expect = 'throw' })) {
    $root = Join-Path $build ('pin-hook-' + [Guid]::NewGuid().ToString('N'))
    $null = New-Item -ItemType Directory -Path $root -Force
    try {
        $dest = Join-Path $root 'boss-presentation-bulletking-room'
        Copy-Item -LiteralPath $fixtureDir -Destination $root -Recurse -Force
        $routePath = Join-Path $dest 'route.json'
        # fixture.route 与 route.json 必须逐字相等（Get-BossRoutePlan 会比对），所以两边一起改。
        $route = Get-Content -LiteralPath $routePath -Raw | ConvertFrom-Json
        $route | Add-Member -NotePropertyName seedBaseline -NotePropertyValue $case.value -Force
        $route | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $routePath -Encoding UTF8
        $fxPath = Join-Path $dest 'fixture.json'
        $fx = Get-Content -LiteralPath $fxPath -Raw | ConvertFrom-Json
        $fx.route | Add-Member -NotePropertyName seedBaseline -NotePropertyValue $case.value -Force
        $fx | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $fxPath -Encoding UTF8
        $planError = ''
        $plan = $null
        try { $plan = Get-BossRoutePlan -FixturePath (Join-Path $dest 'fixture.json') -RoutePlanPath $routePath -RepoRoot $RepoRoot }
        catch { $planError = [string]$_.Exception.Message }
        if ($case.expect -eq 'ok') {
            $planChecks += [pscustomobject]@{ name = $case.name; ok = ($null -ne $plan -and [string]$plan.SeedBaseline -eq 'unknown' -and [string]$plan.SeedBaselineSource -eq 'route.json'); detail = $(if ($plan) { 'value=' + $plan.SeedBaseline + ' source=' + $plan.SeedBaselineSource } else { $planError }) }
        } else {
            $planChecks += [pscustomobject]@{ name = $case.name; ok = ($planError -like '*INVALID(fixture:seed-baseline-vocabulary)*'); detail = $planError }
        }
    } finally {
        if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
    }
}
foreach ($row in $planChecks) { $checks.Add([pscustomobject]@{name=('plan: ' + $row.name);ok=$row.ok;detail=$row.detail}) }

# ---- 变异负控：删掉钩子的写入行 / 删掉夹具的 Arm 调用 ⇒ 对应结构断言必红 ----
function Test-TextAssertion([string]$Text, [string]$Pattern) { return ($Text -match $Pattern) }
$mutantHook = $entryText -replace '(?m)^\s*BossManager\.PriorFloorSelectedBossRoom = Room;\s*$', ''
Check 'mutant: dropping hook write turns assertion red' (-not (Test-TextAssertion $mutantHook '(?s)private static void Prefix\(\).*?BossManager\.PriorFloorSelectedBossRoom = Room;')) ''
$mutantFixture = $fixtureText -replace '(?m)^\s*BossRoomPinSelectHook\.Arm\(pinned\);\s*$', ''
Check 'mutant: dropping Arm call turns assertion red' (-not (Test-TextAssertion $mutantFixture 'BossRoomPinSelectHook\.Arm\(pinned\);')) ''

# ---- ③ 两侧不等 ⇒ 既有比对必须报 route-plan-invalid:routePlan（ProbeBossRoutePlan.ps1:273）----
$root = Join-Path $build ('pin-hook-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $root -Force
try {
    $dest = Join-Path $root 'boss-presentation-bulletking-room'
    Copy-Item -LiteralPath $fixtureDir -Destination $root -Recurse -Force
    $routePath = Join-Path $dest 'route.json'
    $route = Get-Content -LiteralPath $routePath -Raw | ConvertFrom-Json
    $route | Add-Member -NotePropertyName seedBaseline -NotePropertyValue 'matches' -Force
    $route | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $routePath -Encoding UTF8
    $mismatchError = ''
    try { $null = Get-BossRoutePlan -FixturePath (Join-Path $dest 'fixture.json') -RoutePlanPath $routePath -RepoRoot $RepoRoot }
    catch { $mismatchError = [string]$_.Exception.Message }
    Check 'route.json vs fixture.route mismatch rejected (route-plan-invalid:routePlan)' ($mismatchError -like '*INVALID(route-plan-invalid:routePlan)*') $mismatchError
    # 既有比对在 ProbeBossRoutePlan.ps1 的 Test-BossJsonEqual 分支：断言「比对 + throw 相邻」，并报实测行号。
    $lines = Get-Content -LiteralPath $planScript
    $cmpIndex = -1
    for ($i = 0; $i -lt $lines.Count; $i++) { if ($lines[$i] -match 'if \(-not \(Test-BossJsonEqual \$route \$plan\)\)') { $cmpIndex = $i; break } }
    # 实际写法是同一行：if (-not (Test-BossJsonEqual $route $plan)) { throw 'INVALID(route-plan-invalid:routePlan)' }
    $adjacent = ($cmpIndex -ge 0) -and ($lines[$cmpIndex] -match 'INVALID\(route-plan-invalid:routePlan\)')
    Check 'route.json vs fixture.route equality check exists and throws route-plan-invalid:routePlan' $adjacent ('ProbeBossRoutePlan.ps1:' + ($cmpIndex + 1))
} finally {
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
}

# ---- 守卫真值表：条件必须从**源码文本**抽（原文本 + 变异文本），不手写第二份 ----
function Test-PinGuardFromText {
    param([string]$Text, [int]$Selects, [bool]$FirstSelectArmed, [int]$Writes)
    $newGuard = 'if \(BossRoomPinSelectHook\.Selects <= 0 \|\| !BossRoomPinSelectHook\.FirstSelectArmed\)'
    $oldGuard = 'if \(BossRoomPinSelectHook\.Writes <= 0\)'
    if ($Text -match $newGuard) { return (($Selects -le 0) -or (-not $FirstSelectArmed)) }
    if ($Text -match $oldGuard) { return ($Writes -le 0) }
    return $null
}
$newGuardPattern = 'if \(BossRoomPinSelectHook\.Selects <= 0 \|\| !BossRoomPinSelectHook\.FirstSelectArmed\)'
$oldGuardPattern = 'if \(BossRoomPinSelectHook\.Writes <= 0\)'
Check 'guard source: new guard present in fixture text' ($fixtureText -match $newGuardPattern) ''
Check 'guard: selects=2 firstArmed=false => red' ((Test-PinGuardFromText -Text $fixtureText -Selects 2 -FirstSelectArmed $false -Writes 1) -eq $true) 'the exact blind spot minos found'
Check 'guard: selects=1 firstArmed=true => green' ((Test-PinGuardFromText -Text $fixtureText -Selects 1 -FirstSelectArmed $true -Writes 1) -eq $false) ''
Check 'guard: selects=1 firstArmed=false => red' ((Test-PinGuardFromText -Text $fixtureText -Selects 1 -FirstSelectArmed $false -Writes 0) -eq $true) ''
Check 'guard: selects=0 => red' ((Test-PinGuardFromText -Text $fixtureText -Selects 0 -FirstSelectArmed $false -Writes 0) -eq $true) ''
# 真变异：把夹具文本里的新守卫替换成旧守卫，再对**变异文本**重跑同一条断言
$mutantGuard = $fixtureText -replace $newGuardPattern, 'if (BossRoomPinSelectHook.Writes <= 0)'
Check 'mutant: guard reverted to Writes<=0 breaks the guard source assertion' ((-not ($mutantGuard -match $newGuardPattern)) -and ($mutantGuard -match $oldGuardPattern)) ''
Check 'mutant: reverted guard reintroduces the blind spot (selects=2 writes=1 => not red)' ((Test-PinGuardFromText -Text $mutantGuard -Selects 2 -FirstSelectArmed $false -Writes 1) -eq $false) 'blind spot returns under the old guard'

$checks | Format-Table -AutoSize | Out-String -Width 200 | Write-Output
$fail = @($checks | Where-Object { -not $_.ok })
if ($fail.Count) { throw ('pin select hook checks failed: ' + (($fail | ForEach-Object name) -join ',')) }
Write-Output ('PASS bulletking pin select hook checks=' + $checks.Count)
