#Requires -Version 7.0
param([string]$Root = '.')
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $Root).Path
$out = Join-Path $root 'build\boss-presentation-fixture-tests'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$checks = [Collections.Generic.List[object]]::new()
$failed = [Collections.Generic.List[string]]::new()
function Check([string]$Name, [bool]$Pass) {
    $checks.Add([ordered]@{name=$Name;pass=$Pass})
    if (-not $Pass) { $failed.Add($Name) }
}
function Read-Method([string]$Text, [string]$Name) {
    $index = $Text.IndexOf($Name, [StringComparison]::Ordinal)
    if ($index -lt 0) { throw "Missing method $Name" }
    $open = $Text.IndexOf('{', $index)
    $depth = 0
    for ($i=$open; $i -lt $Text.Length; $i++) {
        if ($Text[$i] -eq '{') { $depth++ }
        elseif ($Text[$i] -eq '}') {
            $depth--
            if ($depth -eq 0) { return $Text.Substring($index,$i-$index+1) }
        }
    }
    throw "Unclosed method $Name"
}
function Normalize-Attack([string]$Text) {
    $text = $Text.Replace('BossPresentationGorgunRoomEntry','BossFixture').Replace('bossPresentationGorgunRoomEntry','BossFixture')
    $text = $text.Replace('BossFixtureObservationMode','BossPresentationFixtureObservationMode')
    $text = $text.Replace('BossFixtureRoomCleared(','BossFixtureRoomClearedState(')
    $text = $text.Replace('BossFixtureFindBoss(','BossFixtureFindBossById(')
    $text = $text.Replace('if (clientReplicaSeen) BossFixtureRoomCleared = true;','if (clientReplicaSeen) BossFixtureRoomClearedState = true;')
    $text = $text.Replace('BossFixtureRoomCleared = true;','BossFixtureRoomClearedState = true;')
    $text = $text.Replace('ETGM_MEDUZI_OBSERVE_ONLY','ETGM_BOSS_PRESENTATION_OBSERVE_ONLY')
    $text = $text.Replace('BossFixtureObserveUntil = Time.realtimeSinceStartup + 150f;','BossFixtureObserveUntil = Time.realtimeSinceStartup + BossFixtureRegistrationIdentity.observationSeconds;')
    $text = $text.Replace('BossFixtureRoomClearedState','BossFixtureRoomCleared')
    return ($text -replace '\s+','')
}
$source = [IO.File]::ReadAllText((Join-Path $root 'tests\RealPlayBossPresentationGorgun.cs'))
$shared = [IO.File]::ReadAllText((Join-Path $root 'tests\RealPlayBossPresentationFixture.cs'))
foreach ($pair in @(
    @('BossPresentationGorgunRoomEntryEquipFiveFloorGun','BossFixtureEquipFiveFloorGun'),
    @('BossPresentationGorgunRoomEntryKillBoss','BossFixtureKillBoss'),
    @('BossPresentationGorgunRoomEntryObserveClientFight','BossFixtureObserveClientFight')
)) {
    Check ("unchanged-attack:" + $pair[1]) ((Normalize-Attack (Read-Method $source $pair[0])) -ceq (Normalize-Attack (Read-Method $shared $pair[1])))
}
Check 'native-elevator' ($shared.Contains('elevator.DoDeparture()'))
Check 'multi-floor-native-elevator' ($shared.Contains('while (BossFixtureFloorCounter() < BossFixtureTargetFloor)'))
Check 'real-door-gather' ($shared.Contains('yield return RealPlayBossRoomEntry.Gather(this, room, role, role == "A" ? 0 : 1,'))
Check 'no-floor-clearing-driver' (-not $shared.Contains('RunFloorProgression(') -and -not $shared.Contains('yield return LoadCustomFlowForDebug'))
Check 'no-direct-damage' (-not (Read-Method $shared 'private IEnumerator BossFixtureKillBoss()').Contains('ApplyDamage('))
Check 'no-direct-gun-attack' (-not (Read-Method $shared 'private IEnumerator BossFixtureKillBoss()').Contains('Gun.Attack('))
Check 'named-registration' ($shared.Contains('BossFixtureRegistrationIdentity.testId != BossFixtureInstance') -and $shared.Contains('BossFixtureRegistrationIdentity.bossGuid != BossFixtureBossGuid') -and $shared.Contains('BossFixtureRegistrationIdentity.expectedRoom != BossFixtureRoomName'))
Check 'unregistered-does-not-run' ($shared.Contains('BossFixtureRequireRegistration();'))
Check 'default-incomplete' ($shared.Contains('INCOMPLETE(native-presentation-not-implemented)'))
Check 'presentation-not-auto-pass' ($shared.Contains('BossFixturePresentationObservation.status == "PASS"'))
Check 'no-product-source-required' (-not $shared.Contains('EtgMultiplayerMod.cs'))
Check 'no-new-protocol' (-not $shared.Contains('Revision 139') -and -not $shared.Contains('MaxInnerPayload'))
foreach ($file in @('tests\run_real_play_probe.ps1','tests\fixtures\boss-presentation-template\run.ps1','tests\fixtures\boss-presentation-template\new_fixture.ps1','tests\fixtures\boss-presentation-gorgun-room\run.ps1')) {
    $tokens=$null; $parseErrors=$null
    [Management.Automation.Language.Parser]::ParseFile((Join-Path $root $file),[ref]$tokens,[ref]$parseErrors) | Out-Null
    Check ("powershell-parse:$file") ($parseErrors.Count -eq 0)
}
$generated = Join-Path $root 'tests\fixtures\boss-presentation-meduzi-room'
if (Test-Path -LiteralPath $generated) { throw "Fixture generation output already exists; refusing to overwrite $generated" }
try {
    & (Join-Path $root 'tests\fixtures\boss-presentation-template\new_fixture.ps1') -BossSlug meduzi -Issue 84 -BossGuid c367f00240a64d5d9f3c26484dc35833 -TargetFloor 2 -ExpectedRoomName MeduziRoom01 -BossType Meduzi | Out-Null
    $config = Get-Content -LiteralPath (Join-Path $generated 'fixture.json') -Raw | ConvertFrom-Json
    $observer = [IO.File]::ReadAllText((Join-Path $generated 'RealPlayBossPresentationMeduzi.cs'))
    $issue = [IO.File]::ReadAllText((Join-Path $generated 'issue-registration.md'))
    Check 'generator-test-id' ($config.testId -eq 'boss-presentation-meduzi-room' -and $observer.Contains('testId = "boss-presentation-meduzi-room"'))
    Check 'generator-elevator' ($config.mode -eq 'native-elevator-direct-boss-room')
    Check 'generator-observer-incomplete' ($observer.Contains('observer INCOMPLETE') -and -not $observer.Contains('status = "PASS"'))
    Check 'generator-issue-name' ($issue.Contains('#84') -and $issue.Contains('boss-presentation-meduzi-room'))
    Check 'generator-identity' ($observer.Contains('bossGuid = "c367f00240a64d5d9f3c26484dc35833"') -and $observer.Contains('expectedRoom = "MeduziRoom01"'))
} finally {
    $owned = Get-Item -LiteralPath $generated -ErrorAction SilentlyContinue
    if ($owned -and -not ($owned.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $owned.FullName -Recurse -Force
    }
}
$receiptRoot = Join-Path $root 'tests\fixtures\boss-presentation-gorgun-room\evidence\native-template-01'
$receiptPath = Join-Path $receiptRoot 'wrapper-result.json'
if (Test-Path -LiteralPath $receiptPath) {
    $receipt = Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json
    Check 'native-transport-boundary' ($receipt.transportPassed -eq $true -and $receipt.presentationPassed -eq $false -and $receipt.receipts.A.roomEntry.transport.transport -eq 'descend:warp-elevator' -and $receipt.receipts.B.roomEntry.transport.transport -eq 'descend:warp-elevator')
    Check 'native-attack-boundary' ($receipt.receipts.A.roomEntry.kill.healthZeroSource -eq 'health' -and $receipt.receipts.B.roomEntry.kill.healthZeroSource -eq 'death-remove' -and $receipt.receipts.A.roomEntry.kill.gunId -eq 338)
    Check 'native-not-accepted' ($receipt.receipts.A.roomEntry.observation.status -eq 'INCOMPLETE(native-presentation-not-implemented)' -and $receipt.issueClosureEligible -eq $false)
}
$result = [ordered]@{schema=1;status=$(if($failed.Count){'FAIL'}else{'PASS'});checks=$checks.Count;failures=@($failed);nativeExecution=$false;rows=$checks}
New-Item -ItemType Directory -Path $out -Force | Out-Null
$result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8NoBOM
$result | Select-Object schema,status,checks,failures,nativeExecution | ConvertTo-Json -Depth 4
if ($failed.Count) { exit 1 }
