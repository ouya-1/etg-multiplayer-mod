#Requires -Version 7.0
param(
 [Parameter(Mandatory)][ValidatePattern('^[a-z][a-z0-9]*(?:-[a-z0-9]+)*$')][string]$BossSlug,
 [Parameter(Mandatory)][ValidateRange(1,9999)][int]$Issue,
 [Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{32}$')][string]$BossGuid,
 [Parameter(Mandatory)][ValidateRange(1,8)][int]$TargetFloor,
 [Parameter(Mandatory)][ValidateNotNullOrEmpty()][string]$ExpectedRoomName,
 [Parameter(Mandatory)][ValidatePattern('^[A-Z][A-Za-z0-9]+$')][string]$BossType,
 [ValidateRange(1,600)][int]$ObservationSeconds = 120,
 # 0 = no seed baseline (legacy); a positive value is checked against the confirmed seed table.
 [ValidateRange(0,2147483647)][int]$Seed = 0,
 [switch]$PinBossRoom
)
$ErrorActionPreference = 'Stop'
$testId = "boss-presentation-$BossSlug-room"
if ($BossSlug -eq 'template') { throw 'template is reserved for the shared generator.' }
$destination = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot "../$testId"))
if ($destination -eq [IO.Path]::GetFullPath($PSScriptRoot)) { throw 'Refuse to overwrite shared template.' }
if (Test-Path -LiteralPath $destination) { throw "Fixture already exists: $destination" }
$observerName = "RealPlayBossPresentation$BossType.cs"
New-Item -ItemType Directory -Path $destination | Out-Null
$route = [ordered]@{
    schema = 1; id = $testId; kind = 'elevator-direct'
    steps = @(
        [ordered]@{ index = 0; kind = 'elevator'; expect = [ordered]@{ floor = $TargetFloor }; allowRoomClears = $false },
        [ordered]@{ index = 1; kind = 'boss-door'; expect = [ordered]@{ floor = $TargetFloor; bossGuid = $BossGuid }; allowRoomClears = $false }
    )
    bossDoorStep = 1; gatherRequired = $true; budgetSeconds = 900; saveAdvance = $false; multiActor = $false
}
$config = [ordered]@{ schema=1; testId=$testId; issue=$Issue; bossType=$BossType; bossGuid=$BossGuid; targetFloor=$TargetFloor; seed=$Seed; pinBossRoom=[bool]$PinBossRoom; expectedRoom=[ordered]@{name=$ExpectedRoomName;guid=$null}; observationSeconds=$ObservationSeconds; mode='native-elevator-direct-boss-room'; fixtureHealthMaximum=100; damageEnabled=$true; collisionEnabled=$true; driverFiles=@("tests/fixtures/$testId/RealPlayBossPresentation$BossType.cs"); route=$route }
$config | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $destination 'fixture.json') -Encoding utf8NoBOM
$route | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $destination 'route.json') -Encoding utf8NoBOM
$observer = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'observer.cs.txt'))
$observer = $observer.Replace('__ISSUE__', "$Issue").Replace('__TEST_ID__', $testId).Replace('__BOSS_GUID__', $BossGuid).Replace('__TARGET_FLOOR__', "$TargetFloor").Replace('__ROOM_NAME__', $ExpectedRoomName).Replace('__BOSS_TYPE__', $BossType).Replace('__OBSERVE_SECONDS__', "$ObservationSeconds")
[IO.File]::WriteAllText((Join-Path $destination $observerName), $observer, [Text.UTF8Encoding]::new($false))
$runner = (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'run.ps1') -Raw).Replace('boss-presentation-template', $testId)
# Static contract: a generated wrapper must compare pinUsed against fixture.json and advertise
# both pin/seed switches in go_precheck -Argv; otherwise a pin fixture is silently judged false.
$pinDecision = $runner -match 'pinUsed\s+-ne\s+\[bool\]\$config\.pinBossRoom'
$pinArgv = $runner.Contains("`$precheckArgv += '-BossPresentationFixturePinBossRoom'")
$seedArgv = $runner.Contains("`$precheckArgv += '-Seed'")
$legacyPinFalse = $runner -match 'pinUsed\s+-ne\s+\$false'
if (-not $pinDecision -or -not $pinArgv -or -not $seedArgv -or $legacyPinFalse) {
    throw 'TEMPLATE_PIN_ARGV_INVALID'
}
# Static contract: boss-room-entry requires FloorCount exactly 2 regardless of targetFloor.
# This keeps a floor-1 boss (Bullet King) from failing runner ValidateRange(2,5) before compile.
if ($runner -notmatch '(?m)^\s*FloorCount\s*=\s*2\s*(?:#.*)?$' -or $runner -match 'FloorCount\s*=\s*\[int\]\$config\.targetFloor') {
    throw 'TEMPLATE_FLOORCOUNT_INVALID'
}
Set-Content -LiteralPath (Join-Path $destination 'run.ps1') -Value $runner -Encoding utf8NoBOM
$registration = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'issue-registration.md') -Raw
$registration = $registration.Replace('<test-id>', $testId).Replace('<issue>', "$Issue").Replace('<boss-type>', $BossType).Replace('<floor>', "$TargetFloor").Replace('<guid>', $BossGuid).Replace('<room>', $ExpectedRoomName)
Set-Content -LiteralPath (Join-Path $destination 'issue-registration.md') -Value $registration -Encoding utf8NoBOM
$readme = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'fixture-README.md') -Raw
$readme = $readme.Replace('<test-id>', $testId).Replace('<issue>', "$Issue")
Set-Content -LiteralPath (Join-Path $destination 'README.md') -Value $readme -Encoding utf8NoBOM
[pscustomobject]@{testId=$testId;issue=$Issue;directory=$destination;observer=$observerName} | ConvertTo-Json