#Requires -Version 7.0
# #619 最小夹具：只测「客机飞船弹丸有没有进 0x77」，不跑 boss 战。
# 与 build/run-619-with-game-dir.ps1 同形，只换夹具身份与预算：
#   * 观察窗 40 秒（完整 Past 夹具是 600 秒 + 420 秒击杀后保持）；
#   * 不集结、不登船、不击杀，进 fs_pilot 后客机按住开火 30 秒即写读数。
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateRange(120,1800)][int]$Seconds = 240,
    [ValidateRange(180,1800)][int]$TimeoutSeconds = 420
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$fixture = Join-Path $root 'tests/fixtures/boss-presentation-ship-shot-room'
$config = Get-Content -LiteralPath (Join-Path $fixture 'fixture.json') -Raw | ConvertFrom-Json
if ($config.testId -ne 'boss-presentation-ship-shot-room') { throw 'boss-presentation-ship-shot-room fixture identity required.' }
if ($config.bossGuid -cne 'b98b10fca77d469e80fb45f3c5badec5') { throw 'Exact BossFinalRogue GUID required.' }
$outFull = [IO.Path]::GetFullPath($Out)
$buildRoot = [IO.Path]::GetFullPath((Join-Path $root 'build'))
if (-not $outFull.StartsWith($buildRoot + '\', [StringComparison]::OrdinalIgnoreCase) -or $outFull -eq $buildRoot) { throw 'Out must be a child of repository build/.' }
if (Test-Path -LiteralPath $outFull) { throw 'Out must be fresh; no silent rerun.' }
$driver = Join-Path $fixture 'RealPlayShipShotSync.cs'
$gameDirectory = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon'
if (-not (Test-Path -LiteralPath (Join-Path $gameDirectory 'UnityPlayer.dll'))) { throw 'GAME_DIRECTORY_INCOMPLETE' }
$env:ETGM_BOSS_PRESENTATION_OBSERVE_ONLY = '0'
$arguments = [ordered]@{
    ProductPath = [IO.Path]::GetFullPath($ProductPath)
    OutputDirectory = $outFull
    GameDirectory = $gameDirectory
    BossRoomEntry = 'boss-presentation-ship-shot-room'
    ProgressionStartFloor = 1
    BossRoomTargetFloor = 1
    BossRoomBudget = $Seconds
    BossRoomMode = 'native'
    BossPresentationFixtureSource = $driver
    BossPresentationFixtureId = 'boss-presentation-ship-shot-room'
    BossPresentationFixtureIssue = 619
    BossPresentationFixtureBossGuid = $config.bossGuid
    BossPresentationFixtureTargetFloor = 1
    BossPresentationFixtureRoomName = ''
    BossPresentationFixtureObservationSeconds = [int]$config.observationSeconds
    BossPresentationFixturePostKillHoldSeconds = 1
    BossFixtureGunId = 49
    BossFixtureGunName = ''
    Seed = [int]$config.seed
    RoutePlan = (Join-Path $fixture 'route.json')
    CameraView = 'room'
    RoleCount = 2
    FloorCount = 2
    FreshHost = $true
    BossPresentationFixturePinBossRoom = $true
    DifferentCharacters = $true
    TimeoutSeconds = $TimeoutSeconds
    LaunchGame = $true
    UserAuthorizedLive = $true
    SaveProtectionWaived = $true
}
& (Join-Path $root 'tests/run_real_play_probe.ps1') @arguments *>&1 | Tee-Object -FilePath ($outFull + '.trace.log')
if ($LASTEXITCODE -ne 0) { throw 'NATIVE_RUNNER_FAILED' }
Write-Output "SHIP_SHOT_SYNC_DONE"
