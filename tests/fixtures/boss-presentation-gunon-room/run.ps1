#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateRange(120,1800)][int]$Seconds = 600,
    [ValidateRange(180,2400)][int]$TimeoutSeconds = 1200,
    [switch]$LaunchGame
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$config = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'fixture.json') -Raw | ConvertFrom-Json
if ($config.mode -ne 'native-past-scene-boss-room' -or $config.routeKind -ne 'past-scene' -or $config.scene -ne 'fs_bullet') { throw 'Gunon Past scene identity required.' }
if ($config.bossGuid -cne '39dca963ae2b4688b016089d926308ab') { throw 'Exact Gunon GUID required; Agunim fallback forbidden.' }
$outFull = [IO.Path]::GetFullPath($Out)
$buildRoot = [IO.Path]::GetFullPath((Join-Path $root 'build'))
if (-not $outFull.StartsWith($buildRoot + '\',[StringComparison]::OrdinalIgnoreCase) -or $outFull -eq $buildRoot) { throw 'Out must be a child of repository build/.' }
if (Test-Path -LiteralPath $outFull) { throw 'Out must be fresh; no silent rerun.' }
$driver = Join-Path $PSScriptRoot 'RealPlayBossPresentationGunon.cs'
$arguments = [ordered]@{
    ProductPath = [IO.Path]::GetFullPath($ProductPath)
    OutputDirectory = $outFull
    BossRoomEntry = 'boss-presentation-gunon-room'
    ProgressionStartFloor = 1
    BossRoomTargetFloor = 1
    BossRoomBudget = $Seconds
    BossRoomMode = 'native'
    BossPresentationFixtureSource = $driver
    BossPresentationFixtureId = 'boss-presentation-gunon-room'
    BossPresentationFixtureIssue = 114
    BossPresentationFixtureBossGuid = $config.bossGuid
    BossPresentationFixtureTargetFloor = 0
    BossPresentationFixtureRoomName = 'ROOM_D'
    BossPresentationFixtureObservationSeconds = [int]$config.observationSeconds
    # The victory Ammonomicon page opens after the time-tube credits, past the old 45 s hold. The
    # observer needs to reach it for the N5 cells instead of reporting NOT_REACHED every round.
    BossPresentationFixturePostKillHoldSeconds = 90
    BossFixtureGunId = 378
    BossFixtureGunName = 'Derringer'
    Seed = [int]$config.seed
    RoutePlan = (Join-Path $PSScriptRoot 'route.json')
    CameraView = 'room'
    RoleCount = 2
    FloorCount = 2
    FreshHost = $false
    TimeoutSeconds = $TimeoutSeconds
}
$env:ETGM_BOSS_PRESENTATION_OBSERVE_ONLY = '0'
$preflightOut = Join-Path $buildRoot ('compile-preflight-boss-presentation-gunon-room-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$preflight = [ordered]@{ CompileOnly=$true; ProductPath=$arguments.ProductPath; OutputDirectory=$preflightOut; BossPresentationFixtureSource=$driver; BossPresentationFixtureId='boss-presentation-gunon-room'; RoutePlan=$arguments.RoutePlan }
& (Join-Path $root 'tests/run_real_play_probe.ps1') @preflight *>&1 | Tee-Object -FilePath ($preflightOut + '.log')
if ($LASTEXITCODE -ne 0) { throw 'COMPILE_PREFLIGHT_FAILED' }
$status = 'COMPILE_OK_NOT_LAUNCHED'
if ($LaunchGame) {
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
        if ($entry.transport.routeKind -ne 'past-scene' -or $entry.transport.scene -ne 'fs_bullet' -or
            $entry.room.bossGuidSeen -cne $config.bossGuid -or $entry.room.bossPlacedCount -ne 1 -or
            $lines.room -ne $true -or $lines.gather -ne $true -or $entry.problem -ne '-') { $transport = $false }
    }
    # The fixture writes the observation under roomEntry (RealPlayBossPresentationFixture.cs), not at
    # the receipt root. Reading `$_.observation` there was always null, so even a fully observed run
    # could only ever report INCOMPLETE(native-presentation). A missing nested observation stays a
    # failure; it is not defaulted to observed.
    $observed = $transport -and @($receipts.Values | Where-Object { $_.roomEntry.observation.status -eq 'NATIVE_OBSERVED_REVIEW_REQUIRED' }).Count -eq 2
    $status = if (-not $transport) { 'INCOMPLETE(native-past-transport)' } elseif ($observed) { 'NATIVE_OBSERVED_REVIEW_REQUIRED' } else { 'INCOMPLETE(native-presentation)' }
    [ordered]@{ schema=1; test_id=$config.testId; issue=114; status=$status; transportPassed=$transport;
        presentationPassed=$false; nativeObserved=$observed; productSha256=(Get-FileHash -LiteralPath $arguments.ProductPath).Hash;
        routeKind='past-scene'; scene='fs_bullet'; seed=$config.seed; seedBaseline='not-applicable';
        receipts=$receipts; productAcceptance=$false; issueClosureEligible=$false } |
        ConvertTo-Json -Depth 20 | Set-Content -LiteralPath (Join-Path $outFull 'wrapper-result.json') -Encoding utf8NoBOM
}
Write-Output "GUNON_FIXTURE_STATUS $status"
if ($status -in @('COMPILE_OK_NOT_LAUNCHED','NATIVE_OBSERVED_REVIEW_REQUIRED')) { exit 0 }
exit 1
