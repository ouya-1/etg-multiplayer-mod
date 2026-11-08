#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateRange(120,1800)][int]$Seconds = 900,
    [ValidateRange(180,1800)][int]$TimeoutSeconds = 1500,
    [switch]$LaunchGame
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$config = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'fixture.json') -Raw | ConvertFrom-Json
if ($config.mode -ne 'native-past-scene-boss-room' -or $config.routeKind -ne 'past-scene' -or $config.scene -ne 'fs_pilot') { throw 'Pilot Past scene identity required.' }
if ($config.bossGuid -cne 'b98b10fca77d469e80fb45f3c5badec5') { throw 'Exact BossFinalRogue GUID required.' }
$outFull = [IO.Path]::GetFullPath($Out)
$buildRoot = [IO.Path]::GetFullPath((Join-Path $root 'build'))
if (-not $outFull.StartsWith($buildRoot + '\',[StringComparison]::OrdinalIgnoreCase) -or $outFull -eq $buildRoot) { throw 'Out must be a child of repository build/.' }
if (Test-Path -LiteralPath $outFull) { throw 'Out must be fresh; no silent rerun.' }
$driver = Join-Path $PSScriptRoot 'RealPlayBossPresentationPilotPast.cs'
$arguments = [ordered]@{
    ProductPath = [IO.Path]::GetFullPath($ProductPath)
    OutputDirectory = $outFull
    BossRoomEntry = 'boss-presentation-pilot-past-room'
    ProgressionStartFloor = 1
    BossRoomTargetFloor = 1
    BossRoomBudget = $Seconds
    BossRoomMode = 'native'
    # 不传 GameDirectory 时 `tests/run_real_play_probe.ps1` 会把可执行文件取成
    # `.claude/worktrees/EtG.exe`（worktree 的父目录），那里没有游戏，进程起不来，
    # runner 判 `STARTUP_NO_FRAME_HEARTBEAT A`（w71 实测，`launch.json.executable`
    # 直接写着 `...\.claude\worktrees\EtG.exe`）。
    GameDirectory = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon'
    BossPresentationFixtureSource = $driver
    BossPresentationFixtureId = 'boss-presentation-pilot-past-room'
    BossPresentationFixtureIssue = 108
    BossPresentationFixtureBossGuid = $config.bossGuid
    BossPresentationFixtureTargetFloor = 0
    BossPresentationFixtureRoomName = 'fs_pilot'
    BossPresentationFixtureObservationSeconds = [int]$config.observationSeconds
    # PilotPastController.HandleBossKilled runs a FriendTalker conversation, a native freeze frame
    # (ConvictPastController.FREEZE_FRAME_DURATION), then the full time-tube credits before opening
    # the victory page (decompiled/PilotPastController.cs:282-326). The hold must outlast all of it.
    BossPresentationFixturePostKillHoldSeconds = 420
    BossFixtureGunId = 49
    BossFixtureGunName = ''
    Seed = [int]$config.seed
    RoutePlan = (Join-Path $PSScriptRoot 'route.json')
    CameraView = 'room'
    RoleCount = 2
    FloorCount = 2
    FreshHost = $false
    DifferentCharacters = $true
    TimeoutSeconds = $TimeoutSeconds
}
$env:ETGM_BOSS_PRESENTATION_OBSERVE_ONLY = '0'
$preflightOut = Join-Path $buildRoot ('compile-preflight-boss-presentation-pilot-past-room-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$preflight = [ordered]@{ CompileOnly=$true; ProductPath=$arguments.ProductPath; OutputDirectory=$preflightOut; BossPresentationFixtureSource=$driver; BossPresentationFixtureId='boss-presentation-pilot-past-room'; RoutePlan=$arguments.RoutePlan }
& (Join-Path $root 'tests/run_real_play_probe.ps1') @preflight *>&1 | Tee-Object -FilePath ($preflightOut + '.log')
if ($LASTEXITCODE -ne 0) { throw 'COMPILE_PREFLIGHT_FAILED' }
$status = 'COMPILE_OK_NOT_LAUNCHED'
if ($LaunchGame) {
    $declaredBaseline = if ($null -ne $config.route.PSObject.Properties['seedBaseline']) { [string]$config.route.seedBaseline } else { '' }
    if ($declaredBaseline -and $declaredBaseline -ne 'not-applicable') { throw 'INVALID(fixture:seed-baseline-diverged)' }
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
        $lines = if ($receipt.fourLines -and $receipt.fourLines.room -ne $null) { $receipt.fourLines } else { $entry.fourLines }
        if ($entry.transport.routeKind -ne 'past-scene' -or $entry.transport.scene -ne 'fs_pilot' -or
            $entry.room.bossGuidSeen -cne $config.bossGuid -or $entry.room.bossPlacedCount -ne 1 -or
            $lines.room -ne $true -or $lines.gather -ne $true -or $entry.problem -ne '-') { $transport = $false }
    }
    $observed = $transport -and @($receipts.Values | Where-Object { $_.roomEntry.observation.status -eq 'NATIVE_OBSERVED_REVIEW_REQUIRED' }).Count -eq 2
    $status = if (-not $transport) { 'INCOMPLETE(native-past-transport)' } elseif ($observed) { 'NATIVE_OBSERVED_REVIEW_REQUIRED' } else { 'INCOMPLETE(native-presentation)' }
    [ordered]@{ schema=1; test_id=$config.testId; issue=108; status=$status; transportPassed=$transport;
        presentationPassed=$false; nativeObserved=$observed; productSha256=(Get-FileHash -LiteralPath $arguments.ProductPath).Hash;
        routeKind='past-scene'; scene='fs_pilot'; seed=$config.seed; seedBaseline='not-applicable';
        receipts=$receipts; productAcceptance=$false; issueClosureEligible=$false } |
        ConvertTo-Json -Depth 20 | Set-Content -LiteralPath (Join-Path $outFull 'wrapper-result.json') -Encoding utf8NoBOM
}
Write-Output "PILOT_FIXTURE_STATUS $status"
if ($status -in @('COMPILE_OK_NOT_LAUNCHED','NATIVE_OBSERVED_REVIEW_REQUIRED')) { exit 0 }
exit 1
