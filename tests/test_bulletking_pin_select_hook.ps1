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
Check 'hook receipt exposes armedBeforeSelect' ($entryText -match 'armedBeforeSelect=') ''
Check 'fixture arms hook after resolve' ($fixtureText -match 'BossRoomPinSelectHook\.Arm\(pinned\);') ''
Check 'fixture requires hook ran (pin-never-select)' ($fixtureText -match 'INVALID\(fixture:pin-never-select\)') ''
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

$checks | Format-Table -AutoSize | Out-String -Width 200 | Write-Output
$fail = @($checks | Where-Object { -not $_.ok })
if ($fail.Count) { throw ('pin select hook checks failed: ' + (($fail | ForEach-Object name) -join ',')) }
Write-Output ('PASS bulletking pin select hook checks=' + $checks.Count)
