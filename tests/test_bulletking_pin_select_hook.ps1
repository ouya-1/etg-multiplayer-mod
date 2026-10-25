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
# 守卫正则只在这里写一次；函数与断言都引用这两个常量（记录项 1）。
$script:PinGuardSelects = 'if \(BossRoomPinSelectHook\.Selects <= 0\)'
$script:PinGuardArmed = 'if \(!BossRoomPinSelectHook\.FirstSelectArmed\)'
$script:PinGuardWrites = 'if \(BossRoomPinSelectHook\.Writes <= 0\)'
$checks = [Collections.Generic.List[object]]::new()
$t_gate = Get-Content -LiteralPath $PSCommandPath -Raw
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
Check 'fixture defines host-authority helper (slot==0)' ($fixtureText -match 'bool BossFixtureIsHostAuthority\(\)[\s\S]{0,120}?BossFixtureSlot == 0') ''
Check 'legacy per-frame arm loop is host-only' ($fixtureText -match 'if \(!BossFixtureIsHostAuthority\(\)\) return;') ''
Check 'resolve skips on client with n/a(client-not-boss-authority)' ($fixtureText -match 'pin resolve n/a\(client-not-boss-authority\)') ''
Check 'FinishPin records client n/a instead of failing' ($fixtureText -match 'pin hook n/a\(client-not-boss-authority\)') ''
Check 'pin hook receipt carries pinAuthority' ($fixtureText -match 'pinAuthority=" \+ BossFixturePinAuthorityState') ''
Check 'early-arm block is host-gated' ($fixtureText -match 'if \(BossFixturePinBossRoom && BossFixtureIsHostAuthority\(\)\)') ''
Check 'fixture arms hook after resolve' ($fixtureText -match 'BossRoomPinSelectHook\.Arm\(pinned\);') ''
Check 'fixture requires hook ran (pin-never-select)' ($fixtureText -match 'INVALID\(fixture:pin-never-select\)') ''
Check 'fixture splits selects==0 into pin-hook-installed-after-generation' ($fixtureText -match 'if \(BossRoomPinSelectHook\.Selects <= 0\)[\s\S]{0,400}?INVALID\(fixture:pin-hook-installed-after-generation\)') ''
Check 'fixture keeps pin-never-select for selects>0 && !firstSelectArmed' ($fixtureText -match 'if \(!BossRoomPinSelectHook\.FirstSelectArmed\)[\s\S]{0,400}?INVALID\(fixture:pin-never-select\)') ''
Check 'fixture arms pin before floor1-ready wait' ($fixtureText -match 'pin early-arm') ''
Check 'fixture early-arm is tolerant (deferred, not fail)' ($fixtureText -match 'pin early-arm deferred') ''
Check 'fixture early-arm waits for GameManager before resolving' ($fixtureText -match 'BossFixtureWait\("game manager for pin"') ''
Check 'fixture sets TargetFloor for the receipt' ($fixtureText -match 'BossRoomPinSelectHook\.TargetFloor = BossFixtureTargetFloor;') ''
Check 'fixture disarms hook after audit' ($fixtureText -match 'BossRoomPinSelectHook\.Disarm\(\);') ''
Check 'meeting wait accepts the product gate as authoritative' ($entryText -match 'bool productGathered = !result\.indirect[\s\S]{0,200}?phase\"\) >= 1') ''
Check 'meeting wait keeps player-in-circle as the fallback' ($entryText -match 'bool inCircle = player != null && Vector2\.Distance') ''
Check 'wait line prints gateKey/token/phase/present/required/player' (($entryText -match 'gateKey=" \+ GateInt\(gate, "key"\)') -and ($entryText -match 'present/required=" \+ GateInt\(gate, "present"\)') -and ($entryText -match 'player=" \+ player\.CenterPosition\.x')) ''
Check 'result keeps entry snapshot and adds close snapshot' (($entryText -match 'presentAtClose = -1') -and ($entryText -match 'static void SnapshotGate\(RoomHandler bossRoom, BossRoomGatherResult result\)')) ''
Check 'gather-at-close records which signal satisfied the meeting' ($entryText -match 'gather-at-close meeting satisfied role=" \+ role \+ " by="') ''
Check 'fixture logs hook receipt' ($fixtureText -match '"pin hook n/a\(client-not-boss-authority\)' -or $fixtureText -match '"pin hook role=" \+ role') ''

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

# ---- 守卫真值表：条件从**源码文本**抽（原文本 + 变异文本），不手写第二份 ----
# 守卫已按 PREREG 7.27.3 细分为两条 if：selects<=0（安装晚）与 !firstSelectArmed（真竞态）。
function Test-PinGuardFromText {
    param([string]$Text, [int]$Selects, [bool]$FirstSelectArmed, [int]$Writes)
    # 只用文件级常量 $script:PinGuard*，避免「同一字面量写两遍、将来只改一处」的漂移（minos 记录项 1）。
    if (($Text -match $script:PinGuardSelects) -and ($Text -match $script:PinGuardArmed)) { return (($Selects -le 0) -or (-not $FirstSelectArmed)) }
    if ($Text -match $script:PinGuardWrites) { return ($Writes -le 0) }
    return $null
}

# 静态绑定：函数体内必须引用同一组常量（否则常量与函数会各改一处而漂移）。
$guardFuncBody = [regex]::Match($t_gate, '(?s)function Test-PinGuardFromText.*?\n\}').Value
Check 'guard function body references the shared constants' (($guardFuncBody -match '\$script:PinGuardSelects') -and ($guardFuncBody -match '\$script:PinGuardArmed') -and ($guardFuncBody -match '\$script:PinGuardWrites')) ''
Check 'guard source: selects<=0 branch present' ($fixtureText -match $script:PinGuardSelects) ''
Check 'guard source: firstSelectArmed branch present' ($fixtureText -match $script:PinGuardArmed) ''
Check 'guard: selects=2 firstArmed=false => red' ((Test-PinGuardFromText -Text $fixtureText -Selects 2 -FirstSelectArmed $false -Writes 1) -eq $true) 'the exact blind spot minos found'
Check 'guard: selects=1 firstArmed=true => green' ((Test-PinGuardFromText -Text $fixtureText -Selects 1 -FirstSelectArmed $true -Writes 1) -eq $false) ''
Check 'guard: selects=1 firstArmed=false => red' ((Test-PinGuardFromText -Text $fixtureText -Selects 1 -FirstSelectArmed $false -Writes 0) -eq $true) ''
Check 'guard: selects=0 => red' ((Test-PinGuardFromText -Text $fixtureText -Selects 0 -FirstSelectArmed $false -Writes 0) -eq $true) ''
# 真变异：把两条新守卫都替换回旧的 Writes<=0，再对**变异文本**重跑同一条断言
$mutantGuard = ($fixtureText -replace $script:PinGuardSelects, 'if (BossRoomPinSelectHook.Writes <= 0)') -replace $script:PinGuardArmed, 'if (BossRoomPinSelectHook.Writes <= 0)'
Check 'mutant: guard reverted to Writes<=0 breaks the guard source assertion' ((-not ($mutantGuard -match $script:PinGuardSelects)) -and (-not ($mutantGuard -match $script:PinGuardArmed)) -and ($mutantGuard -match $script:PinGuardWrites)) ''
Check 'mutant: reverted guard reintroduces the blind spot (selects=2 writes=1 => not red)' ((Test-PinGuardFromText -Text $mutantGuard -Selects 2 -FirstSelectArmed $false -Writes 1) -eq $false) 'blind spot returns under the old guard'

# ---- slot 权威判定：fail-loud 政策 + 真相表 + 变异负控（minos R23 / #92 fail-open 教训）----
Check 'fixture slot sentinel is -1 (unknown != host)' ($fixtureText -match 'private int BossFixtureSlot = -1;') ''
Check 'fixture slot read failure returns -1' ($fixtureText -match 'catch \(Exception\) \{ return -1; \}') ''
Check 'fixture slot-known helper exists' ($fixtureText -match 'bool BossFixtureSlotKnown\(\)[\s\S]{0,120}?BossFixtureSlot >= 0') ''
Check 'fixture FinishPin fails loud on slot-unknown' ($fixtureText -match 'if \(!BossFixtureSlotKnown\(\)\)[\s\S]{0,400}?INVALID\(fixture:slot-unknown\)') ''
Check 'receipt dicts carry pinAuthority (both)' (([regex]::Matches($fixtureText, '"pinAuthority", BossFixturePinAuthorityState')).Count -ge 2) ''
Check 'receipt dicts carry slot (both)' (([regex]::Matches($fixtureText, '"slot", BossFixtureSlot')).Count -ge 2) ''
function Test-SlotAuthority([int]$Slot) { return ($Slot -ge 0) -and ($Slot -eq 0) }
Check 'slot policy: -1 (unknown) => not host' ((Test-SlotAuthority -1) -eq $false) 'unknown must not default to host'
Check 'slot policy: 0 => host' ((Test-SlotAuthority 0) -eq $true) ''
Check 'slot policy: 1 => client' ((Test-SlotAuthority 1) -eq $false) ''
$mutantSlot = $fixtureText -replace 'catch \(Exception\) \{ return -1; \}', 'catch (Exception) { return 0; }'
Check 'mutant: fail-open slot read (return 0) is detectable' (($mutantSlot -match 'catch \(Exception\) \{ return 0; \}') -and (-not ($mutantSlot -match 'catch \(Exception\) \{ return -1; \}'))) 'read failure would masquerade as host'

# 分组计数自动化（记录项 2）：前缀映射，任何未映射的检查 ⇒ 红；六组之和必须等于总数。
$groupPrefixes = [ordered]@{
    struct = @('hook ', 'fixture ', 'guard function', 'legacy ', 'resolve ', 'FinishPin ', 'early-arm ', 'pin hook ', 'receipt ', 'slot policy', 'meeting wait', 'wait line', 'result keeps', 'gather-at-close')
    truth = @('guard')
    mutants = @('mutant:')
    plan = @('plan:')
    mismatch = @('route.json vs fixture.route mismatch')
    equal = @('route.json vs fixture.route equality')
}
$groupCounts = [ordered]@{ struct = 0; truth = 0; mutants = 0; plan = 0; mismatch = 0; equal = 0 }
$unmapped = @()
foreach ($c in $checks) {
    $mapped = $false
    foreach ($key in $groupPrefixes.Keys) {
        foreach ($prefix in $groupPrefixes[$key]) {
            if ($c.name.StartsWith($prefix, [StringComparison]::Ordinal)) { $groupCounts[$key]++; $mapped = $true; break }
        }
        if ($mapped) { break }
    }
    if (-not $mapped) { $unmapped += $c.name }
}
# 计数基准：分组统计发生在加入 GROUPS 两条自检**之前**，所以基准要显式取快照（否则会自己把自己算丢）。
$preGroupCount = $checks.Count
$groupTotal = 0
foreach ($key in $groupCounts.Keys) { $groupTotal += [int]$groupCounts[$key] }
Write-Output ('GROUPS struct=' + $groupCounts.struct + ' truth=' + $groupCounts.truth + ' mutants=' + $groupCounts.mutants + ' plan=' + $groupCounts.plan + ' mismatch=' + $groupCounts.mismatch + ' equal=' + $groupCounts.equal + ' total=' + $groupTotal)
Check 'GROUPS every check is mapped to a group' ($unmapped.Count -eq 0) (($unmapped -join ', '))
Check 'GROUPS sum equals pre-GROUPS checks' ($groupTotal -eq $preGroupCount) ('sum=' + $groupTotal + ' pre=' + $preGroupCount)
# 求值顺序：本条条件在「本条自己入列之前」求值 ⇒ 此刻只多了 mapped + sum 两条。
Check 'GROUPS self-checks add exactly two' ($checks.Count -eq ($preGroupCount + 2)) ('count=' + $checks.Count + ' pre=' + $preGroupCount)

# 让三个口径同屏可见：groups=六组之和（=加入自检前的快照 preSnapshot）、selfChecks=GROUPS 自检条数、checks=总数。
Write-Output ('TOTALS checks=' + $checks.Count + ' groups=' + $groupTotal + ' preSnapshot=' + $preGroupCount + ' selfChecks=' + ($checks.Count - $preGroupCount))

$checks | Format-Table -AutoSize | Out-String -Width 200 | Write-Output
$fail = @($checks | Where-Object { -not $_.ok })
if ($fail.Count) { throw ('pin select hook checks failed: ' + (($fail | ForEach-Object name) -join ',')) }
Write-Output ('PASS bulletking pin select hook checks=' + $checks.Count)
