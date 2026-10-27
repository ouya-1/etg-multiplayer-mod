#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateRange(120,1800)][int]$Seconds = 1200,
    [ValidateRange(180,1800)][int]$TimeoutSeconds = 1800,
    [switch]$LaunchGame
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$config = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'fixture.json') -Raw | ConvertFrom-Json
if ($config.mode -ne 'native-past-scene-boss-room' -or $config.routeKind -ne 'past-scene' -or $config.scene -ne 'fs_guide') { throw 'Hunter Past scene identity required.' }
if ($config.bossGuid -cne '8d441ad4e9924d91b6070d5b3438d066') { throw 'Exact BossFinalGuide GUID required.' }
$outFull = [IO.Path]::GetFullPath($Out)
$buildRoot = [IO.Path]::GetFullPath((Join-Path $root 'build'))
if (-not $outFull.StartsWith($buildRoot + '\',[StringComparison]::OrdinalIgnoreCase) -or $outFull -eq $buildRoot) { throw 'Out must be a child of repository build/.' }
if (Test-Path -LiteralPath $outFull) { throw 'Out must be fresh; no silent rerun.' }
$driver = Join-Path $PSScriptRoot 'RealPlayBossPresentationHunterPast.cs'
$arguments = [ordered]@{
    ProductPath = [IO.Path]::GetFullPath($ProductPath)
    OutputDirectory = $outFull
    BossRoomEntry = 'boss-presentation-hunter-past-room'
    ProgressionStartFloor = 1
    BossRoomTargetFloor = 1
    BossRoomBudget = $Seconds
    BossRoomMode = 'native'
    BossPresentationFixtureSource = $driver
    BossPresentationFixtureId = 'boss-presentation-hunter-past-room'
    BossPresentationFixtureIssue = 110
    BossPresentationFixtureBossGuid = $config.bossGuid
    BossPresentationFixtureTargetFloor = 0
    BossPresentationFixtureRoomName = 'fs_guide'
    BossPresentationFixtureObservationSeconds = [int]$config.observationSeconds
    # The victory Ammonomicon page opens only after the authored time-tube credits finish
    # (GuidePastController.cs:328), and the team settlement is requested from that same call. A 90 s
    # hold ends the observation window inside the credits, so every round reported
    # victorySettlement=false without ever reaching the step that sets it. 480 s covers the freeze,
    # the phantom ending, the full credits scroll and the settlement request on both ends.
    BossPresentationFixturePostKillHoldSeconds = 600
    # Native asset brave_resources_001: Sniper Rifle pickupId 49, projectile
    # baseData.range=1000 / damage=26 / speed=200. The fixed WolfBot is ~32 cells
    # from the Past room centre; Derringer's short-range bullets never reach it.
    # Keep ordinary Gun/Projectile damage and collision; only choose a gun that can reach.
    BossFixtureGunId = 49
    BossFixtureGunName = ''

    Seed = [int]$config.seed
    RoutePlan = (Join-Path $PSScriptRoot 'route.json')
    CameraView = 'room'
    RoleCount = 2
    FloorCount = 2
    FreshHost = $false
    # fs_guide is the Hunter/Guide Past room, and GuidePastController.HandleDogGoingNuts reads
    # m_guide.companions[0] unconditionally (GuidePastController.cs:158-160). Slot 0 must be the
    # Guide so the scene runs its own authored dog beat instead of throwing NullReferenceException
    # on a dogless Pilot -- that native exception aborted the A-side probe with RUNTIME_EXCEPTION.
    DifferentCharacters = $true
    TimeoutSeconds = $TimeoutSeconds
}
$env:ETGM_BOSS_PRESENTATION_OBSERVE_ONLY = '0'
$preflightOut = Join-Path $buildRoot ('compile-preflight-boss-presentation-hunter-past-room-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$preflight = [ordered]@{ CompileOnly=$true; ProductPath=$arguments.ProductPath; OutputDirectory=$preflightOut; BossPresentationFixtureSource=$driver; BossPresentationFixtureId='boss-presentation-hunter-past-room'; RoutePlan=$arguments.RoutePlan }
& (Join-Path $root 'tests/run_real_play_probe.ps1') @preflight *>&1 | Tee-Object -FilePath ($preflightOut + '.log')
if ($LASTEXITCODE -ne 0) { throw 'COMPILE_PREFLIGHT_FAILED' }
$status = 'COMPILE_OK_NOT_LAUNCHED'
if ($LaunchGame) {
    # A Past scene is not a seeded mainline boss table, so these fixtures declare
    # route.seedBaseline = 'not-applicable'. Any other declared baseline is a comparison this
    # wrapper does not implement; refuse instead of silently reporting an unchecked run.
    $declaredBaseline = if ($null -ne $config.route.PSObject.Properties['seedBaseline']) { [string]$config.route.seedBaseline } else { '' }
    if ($LaunchGame -and $declaredBaseline -and $declaredBaseline -ne 'not-applicable') { throw 'INVALID(fixture:seed-baseline-diverged)' }
    $arguments.LaunchGame = $true
    $arguments.UserAuthorizedLive = $true
    $arguments.SaveProtectionWaived = $true
    & (Join-Path $root 'tests/run_real_play_probe.ps1') @arguments *>&1 | Tee-Object -FilePath ($outFull + '.trace.log')
    if ($LASTEXITCODE -ne 0) { throw 'NATIVE_RUNNER_FAILED' }
    $status = 'INCOMPLETE(native-review-required)'
    $receipts = @{}
    foreach ($role in @('A','B')) {
        $path = Join-Path (Join-Path $outFull $role) 'projectile-instance.json'
        if (Test-Path -LiteralPath $path) { $receipts[$role] = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json }
    }
    $transport = $receipts.Count -eq 2
    foreach ($receipt in $receipts.Values) {
        $entry = $receipt.roomEntry
        # FullSerializer emits $ref for a dictionary that already appeared elsewhere in the receipt,
        # so roomEntry.fourLines is a pointer while the same four-line result sits at the top level.
        # Read the resolved copy and treat an unreadable shape as failure rather than as pass.
        $lines = if ($receipt.fourLines -and $receipt.fourLines.room -ne $null) { $receipt.fourLines } else { $entry.fourLines }
        if ($entry.transport.routeKind -ne 'past-scene' -or $entry.transport.scene -ne 'fs_guide' -or
            $entry.room.bossGuidSeen -cne $config.bossGuid -or $entry.room.bossPlacedCount -ne 1 -or
            $lines.room -ne $true -or $lines.gather -ne $true -or $entry.problem -ne '-') { $transport = $false }
    }
    # The fixture writes the observation under roomEntry (RealPlayBossPresentationFixture.cs), not at
    # the receipt root. Reading `$_.observation` there was always null, so even a fully observed run
    # could only ever report INCOMPLETE(native-presentation). A missing nested observation stays a
    # failure; it is not defaulted to observed.
    $observed = $transport -and @($receipts.Values | Where-Object { $_.roomEntry.observation.status -eq 'NATIVE_OBSERVED_REVIEW_REQUIRED' }).Count -eq 2
    $status = if (-not $transport) { 'INCOMPLETE(native-past-transport)' } elseif ($observed) { 'NATIVE_OBSERVED_REVIEW_REQUIRED' } else { 'INCOMPLETE(native-presentation)' }
    [ordered]@{ schema=1; test_id=$config.testId; issue=110; status=$status; transportPassed=$transport;
        presentationPassed=$false; nativeObserved=$observed; productSha256=(Get-FileHash -LiteralPath $arguments.ProductPath).Hash;
        routeKind='past-scene'; scene='fs_guide'; seed=$config.seed; seedBaseline='not-applicable';
        receipts=$receipts; productAcceptance=$false; issueClosureEligible=$false } |
        ConvertTo-Json -Depth 20 | Set-Content -LiteralPath (Join-Path $outFull 'wrapper-result.json') -Encoding utf8NoBOM
}
Write-Output "HUNTER_FIXTURE_STATUS $status"
if ($status -in @('COMPILE_OK_NOT_LAUNCHED','NATIVE_OBSERVED_REVIEW_REQUIRED')) { exit 0 }
exit 1
