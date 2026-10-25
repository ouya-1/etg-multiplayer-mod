# Offline contract tests for the Boss route extension (no game, no compile).
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ProbeBossRoutePlan.ps1')
$repo = Split-Path -Parent $PSScriptRoot
$temp = Join-Path ([IO.Path]::GetTempPath()) ('boss-route-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path (Join-Path $temp 'tests') -Force
$clean = Join-Path $temp 'tests/driver-clean.cs'
$spawn = Join-Path $temp 'tests/driver-spawn.cs'
[IO.File]::WriteAllText($clean, 'public class CleanDriver { }')
[IO.File]::WriteAllText($spawn, 'class Bad { void F() { AIActor.Spawn(prefab, point, room); } }')
$passes = 0
$failures = 0

function Write-Fixture {
    param([string]$Name, $Route, [string[]]$Drivers, [int]$Floor = 2,
        [int]$Seed = 0, [bool]$PinBossRoom = $false, [string]$ExpectedRoom = 'TestRoom', [string]$SaveMode = 'fresh')
    $fixture = [ordered]@{
        schema = 1; testId = $Name; issue = 86; bossType = 'Cannonbalrog'
        bossGuid = '5e0af7f7d9de4755a68d2fd3bbc15df4'; targetFloor = $Floor
        seed = $Seed; pinBossRoom = $PinBossRoom; saveMode = $SaveMode
        expectedRoom = @{ name = $ExpectedRoom; guid = $null }; observationSeconds = 120
        mode = 'native-elevator-direct-boss-room'; driverFiles = @($Drivers)
    }
    if ($null -ne $Route) { $fixture.route = $Route }
    $path = Join-Path $temp ($Name + '.json')
    $fixture | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $path -Encoding UTF8
    return $path
}

function Copy-Route {
    param($Value)
    return ($Value | ConvertTo-Json -Depth 12 | ConvertFrom-Json)
}

function Assert-Problem {
    param([string]$Code)
    if (-not [string]::IsNullOrEmpty($Code)) { throw $Code }
}

function Invoke-Case {
    param([string]$Name, [scriptblock]$Action, [string]$Expected)
    try {
        $null = & $Action
        if ($Expected -eq '') { $script:passes++; Write-Output ("PASS " + $Name + " -> no error") }
        else { $script:failures++; Write-Output ("FAIL " + $Name + " expected=" + $Expected + " actual=<none>") }
    }
    catch {
        $actual = $_.Exception.Message
        if ($actual -like ($Expected + '*')) { $script:passes++; Write-Output ("PASS " + $Name + " -> " + $actual) }
        else { $script:failures++; Write-Output ("FAIL " + $Name + " expected=" + $Expected + " actual=" + $actual) }
    }
}

$baseSteps = @(
    @{ index = 0; kind = 'elevator'; expect = @{ floor = 2; roomName = 'TestRoom' }; allowRoomClears = $false },
    @{ index = 1; kind = 'boss-door'; expect = @{ floor = 2; roomName = 'TestRoom'; bossGuid = '5e0af7f7d9de4755a68d2fd3bbc15df4' }; allowRoomClears = $false }
)
$route = [ordered]@{
    schema = 1; id = 'boss-presentation-test-room'; kind = 'elevator-direct'
    steps = $baseSteps; bossDoorStep = 1; gatherRequired = $true; budgetSeconds = 600
    saveAdvance = $false; multiActor = $false
}
$legacyFixture = Write-Fixture -Name 'boss-presentation-legacy-room' -Route $null -Drivers @('tests/driver-clean.cs')
$routeFixture = Write-Fixture -Name 'boss-presentation-test-room' -Route $route -Drivers @('tests/driver-clean.cs')

Invoke-Case 'positive-legacy-no-route' {
    $plan = Get-BossRoutePlan -FixturePath $legacyFixture -RepoRoot $temp
    if (-not $plan.Legacy) { throw 'legacy flag false' }
} ''
Invoke-Case 'positive-single-step-route' {
    $planFile = Join-Path $temp 'route-plan.json'
    $route | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $planFile -Encoding UTF8
    $plan = Get-BossRoutePlan -FixturePath $routeFixture -RoutePlanPath $planFile -RepoRoot $temp
    if ($plan.Legacy -or -not $plan.RoutePlanSha256) { throw 'route plan not loaded' }
} ''

Invoke-Case 'negative-route-plan-missing' {
    Get-BossRoutePlan -FixturePath $routeFixture -RepoRoot $temp
} 'INVALID(route-plan-missing)'

Invoke-Case 'negative-route-plan-mismatch' {
    $bad = Copy-Route $route; $bad.budgetSeconds = 601
    $badFile = Join-Path $temp 'route-bad.json'
    $bad | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $badFile -Encoding UTF8
    Get-BossRoutePlan -FixturePath $routeFixture -RoutePlanPath $badFile -RepoRoot $temp
} 'INVALID(route-plan-invalid:routePlan)'

Invoke-Case 'negative-target-tileset' {
    $bad = Copy-Route $route; $bad.id = 'boss-presentation-tileset-room'; $bad | Add-Member -NotePropertyName targetTileset -NotePropertyValue 'NOT_A_TILESET' -Force
    $f = Write-Fixture -Name 'boss-presentation-tileset-room' -Route $bad -Drivers @('tests/driver-clean.cs') -Floor 0
    Get-BossRoutePlan -FixturePath $f -RepoRoot $temp
} 'INVALID(route-plan-invalid:targetTileset)'

Invoke-Case 'negative-direct-spawn' {
    $f = Write-Fixture -Name 'boss-presentation-spawn-room' -Route $null -Drivers @('tests/driver-spawn.cs')
    Get-BossRoutePlan -FixturePath $f -RepoRoot $temp
} 'INVALID(fixture-noncompliant:direct-spawn)'

Invoke-Case 'negative-driver-file-missing' {
    $f = Write-Fixture -Name 'boss-presentation-nodriver-room' -Route $null -Drivers @('tests/not-there.cs')
    Get-BossRoutePlan -FixturePath $f -RepoRoot $temp
} 'INVALID(route-plan-invalid:driverFiles)'

$rows = @(
    [pscustomobject]@{ role = 'A'; index = 0; kind = 'elevator'; floor = 2; tileset = 'MINEGEON'; roomName = 'TestRoom'; gather = $false },
    [pscustomobject]@{ role = 'A'; index = 1; kind = 'boss-door'; floor = 2; tileset = 'MINEGEON'; roomName = 'TestRoom'; gather = $true }
)
Invoke-Case 'negative-route-step-missing' {
    Assert-Problem (Get-BossRouteReceiptProblem -Role 'A' -Route $route -Rows @($rows[1]))
} 'INVALID(route-step:0:missing-A)'
Invoke-Case 'negative-floor-mismatch' {
    $bad = @($rows[0], $rows[1]); $bad[0] = [pscustomobject]@{ role = 'A'; index = 0; kind = 'elevator'; floor = 3; tileset = 'MINEGEON'; roomName = 'TestRoom'; gather = $false }
    Assert-Problem (Get-BossRouteReceiptProblem -Role 'A' -Route $route -Rows $bad)
} 'INVALID(route-step:0:floor-mismatch)'
Invoke-Case 'negative-room-mismatch' {
    $bad = @($rows[0], $rows[1]); $bad[0] = [pscustomobject]@{ role = 'A'; index = 0; kind = 'elevator'; floor = 2; tileset = 'MINEGEON'; roomName = 'Other'; gather = $false }
    Assert-Problem (Get-BossRouteReceiptProblem -Role 'A' -Route $route -Rows $bad)
} 'INVALID(route-step:0:room-mismatch)'
Invoke-Case 'negative-tileset-mismatch' {
    $badRoute = Copy-Route $route
    $badRoute.steps[0].expect | Add-Member -NotePropertyName tileset -NotePropertyValue 'MINEGEON' -Force
    $bad = @($rows[0], $rows[1]); $bad[0] = [pscustomobject]@{ role = 'A'; index = 0; kind = 'elevator'; floor = 2; tileset = 'FORGEGEON'; roomName = 'TestRoom'; gather = $false }
    Assert-Problem (Get-BossRouteReceiptProblem -Role 'A' -Route $badRoute -Rows $bad)
} 'INVALID(route-step:0:tileset-mismatch)'
Invoke-Case 'negative-precondition-unmet' {
    $bad = @($rows[0], $rows[1]); $bad[0] = [pscustomobject]@{ role = 'A'; index = 0; kind = 'elevator'; floor = 2; tileset = 'MINEGEON'; roomName = 'TestRoom'; gather = $false; preconditionUnmet = 'door-closed' }
    Assert-Problem (Get-BossRouteReceiptProblem -Role 'A' -Route $route -Rows $bad)
} 'INVALID(route-step:0:precondition-unmet:door-closed)'
Invoke-Case 'negative-player-died' {
    $bad = @($rows[0], $rows[1]); $bad[1] = [pscustomobject]@{ role = 'A'; index = 1; kind = 'boss-door'; floor = 2; roomName = 'TestRoom'; gather = $true; died = $true }
    Assert-Problem (Get-BossRouteReceiptProblem -Role 'A' -Route $route -Rows $bad)
} 'INVALID(route-step:1:player-died)'
Invoke-Case 'negative-gather-missing' {
    $bad = @($rows[0], $rows[1]); $bad[1] = [pscustomobject]@{ role = 'A'; index = 1; kind = 'boss-door'; floor = 2; roomName = 'TestRoom'; gather = $false }
    Assert-Problem (Get-BossRouteReceiptProblem -Role 'A' -Route $route -Rows $bad)
} 'INVALID(route-gather-missing:A)'
Invoke-Case 'negative-bossdoor-missing' {
    $bad = @($rows[0], $rows[1]); $bad[1] = [pscustomobject]@{ role = 'A'; index = 1; kind = 'elevator'; floor = 2; roomName = 'TestRoom'; gather = $true }
    Assert-Problem (Get-BossRouteReceiptProblem -Role 'A' -Route $route -Rows $bad)
} 'INVALID(route-bossdoor-missing)'
Invoke-Case 'negative-save-drift' {
    Assert-Problem (Get-BossSaveAdvanceProblem -Diff @(@{ path = 'SlotA.save'; state = 'changed' }) -Allowed @{})
} 'INVALID(save-drift:SlotA.save)'
Invoke-Case 'positive-seed-baseline-match' {
    $f = Write-Fixture -Name 'boss-presentation-seed-match-room' -Route $null -Drivers @('tests/driver-clean.cs') -Seed 892748981 -SaveMode 'unlocked' -ExpectedRoom 'MeduziRoom01'
    $plan = Get-BossRoutePlan -FixturePath $f -RepoRoot $temp
    if ($plan.SeedBaseline -ne 'matches' -or $plan.Seed -ne 892748981) { throw ('seed baseline=' + $plan.SeedBaseline) }
} ''
Invoke-Case 'negative-seed-baseline-diverged' {
    $f = Write-Fixture -Name 'boss-presentation-seed-wrong-room' -Route $null -Drivers @('tests/driver-clean.cs') -Seed 892748981 -ExpectedRoom 'BashelliskRoom01'
    Get-BossRoutePlan -FixturePath $f -RepoRoot $temp
} 'INVALID(fixture:seed-baseline-diverged)'
Invoke-Case 'positive-pin-overrides-seed-baseline' {
    $f = Write-Fixture -Name 'boss-presentation-seed-pin-room' -Route $null -Drivers @('tests/driver-clean.cs') -Seed 892748981 -PinBossRoom $true -ExpectedRoom 'BashelliskRoom01'
    $plan = Get-BossRoutePlan -FixturePath $f -RepoRoot $temp
    if (-not $plan.PinBossRoom -or $plan.SeedBaseline -ne 'diverged') { throw ('pin=' + $plan.PinBossRoom + ' baseline=' + $plan.SeedBaseline) }
} ''
Invoke-Case 'positive-beholster-seed-baseline-match' {
    $f = Write-Fixture -Name 'boss-presentation-beholster-seed-match-room' -Floor 2 -Drivers @('tests/driver-clean.cs') -Seed 3 -SaveMode 'fresh' -ExpectedRoom 'BeholsterRoom_AG&D_04'
    $j = Get-Content -LiteralPath $f -Raw | ConvertFrom-Json
    $j | Add-Member -NotePropertyName seedBaseline -NotePropertyValue @{ room = 'BeholsterRoom_AG&D_04'; dungeonSha = '52C6F13C' } -Force
    $j | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $f -Encoding UTF8
    $plan = Get-BossRoutePlan -FixturePath $f -RepoRoot $temp
    if ($plan.SeedBaseline -ne 'matches' -or $plan.Seed -ne 3 -or $plan.SeedRoom.room -ne 'BeholsterRoom_AG&D_04') { throw ('seed=' + $plan.Seed + ' baseline=' + $plan.SeedBaseline) }
} ''
Invoke-Case 'negative-beholster-seed-4-fail-closed' {
    $f = Write-Fixture -Name 'boss-presentation-beholster-seed-4-room' -Floor 2 -Drivers @('tests/driver-clean.cs') -Seed 4 -SaveMode 'fresh' -ExpectedRoom 'BeholsterRoom_AG&D_04'
    Get-BossRoutePlan -FixturePath $f -RepoRoot $temp
} 'INVALID(fixture:seed-baseline-diverged)'
Invoke-Case 'negative-beholster-fixture-namepattern-diverged' {
    $f = Write-Fixture -Name 'boss-presentation-beholster-namepattern-room' -Floor 2 -Drivers @('tests/driver-clean.cs') -Seed 3 -SaveMode 'fresh' -ExpectedRoom 'BeholsterRoom_AG&D_04'
    $j = Get-Content -LiteralPath $f -Raw | ConvertFrom-Json
    $j.expectedRoom = [pscustomobject]@{ namePattern = 'WrongPrefix'; guid = $null }
    $j | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $f -Encoding UTF8
    Get-BossRoutePlan -FixturePath $f -RepoRoot $temp
} 'INVALID(fixture:seed-baseline-diverged)'
Invoke-Case 'negative-beholster-baseline-room-mutated' {
    $oldRoom = $script:BossSeedRoomBaselines['2:3:fresh'].room
    try {
        $script:BossSeedRoomBaselines['2:3:fresh'].room = 'WrongRoom'
        $f = Write-Fixture -Name 'boss-presentation-beholster-baseline-room-room' -Floor 2 -Drivers @('tests/driver-clean.cs') -Seed 3 -SaveMode 'fresh' -ExpectedRoom 'BeholsterRoom_AG&D_04'
        Get-BossRoutePlan -FixturePath $f -RepoRoot $temp
    } finally { $script:BossSeedRoomBaselines['2:3:fresh'].room = $oldRoom }
} 'INVALID(fixture:seed-baseline-diverged)'
Invoke-Case 'negative-beholster-baseline-sha-mutated' {
    $oldSha = $script:BossSeedRoomBaselines['2:3:fresh'].dungeonSha
    try {
        $script:BossSeedRoomBaselines['2:3:fresh'].dungeonSha = '00000000'
        $f = Write-Fixture -Name 'boss-presentation-beholster-baseline-sha-room' -Floor 2 -Drivers @('tests/driver-clean.cs') -Seed 3 -SaveMode 'fresh' -ExpectedRoom 'BeholsterRoom_AG&D_04'
        $j = Get-Content -LiteralPath $f -Raw | ConvertFrom-Json
        $j | Add-Member -NotePropertyName seedBaseline -NotePropertyValue @{ room = 'BeholsterRoom_AG&D_04'; dungeonSha = '52C6F13C' } -Force
        $j | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $f -Encoding UTF8
        Get-BossRoutePlan -FixturePath $f -RepoRoot $temp
    } finally { $script:BossSeedRoomBaselines['2:3:fresh'].dungeonSha = $oldSha }
} 'INVALID(fixture:seed-baseline-diverged)'
Invoke-Case 'negative-highpriest-wrong-seed' {
    $f = Write-Fixture -Name 'boss-presentation-highpriest-wrong-seed-room' -Floor 4 -Drivers @('tests/driver-clean.cs') -Seed 11 -ExpectedRoom 'HighPriestRoom01'
    Get-BossRoutePlan -FixturePath $f -RepoRoot $temp
} 'INVALID(fixture:seed-baseline-diverged)'

Write-Output ("SUMMARY pass=" + $passes + " fail=" + $failures + " temp=" + $temp)
if ($failures -ne 0) { exit 1 }
