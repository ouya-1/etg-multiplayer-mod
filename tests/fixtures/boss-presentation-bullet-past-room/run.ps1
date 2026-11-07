#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateRange(120,1800)][int]$Seconds = 900,
    [ValidateRange(180,1800)][int]$TimeoutSeconds = 1500,
    [switch]$CompileOnly
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$config = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'fixture.json') -Raw | ConvertFrom-Json
if ($config.mode -ne 'native-past-scene-boss-room' -or $config.routeKind -ne 'past-scene' -or $config.scene -ne 'fs_bullet') {
    throw 'Bullet Past scene identity required.'
}
if ($config.bossGuid -cne '1ffc5cf829894f0dbb7f7c0ec9785af7') { throw 'Exact BossFinalBullet_Agunim GUID required.' }
if ($config.bossGuids.Count -ne 2 -or $config.bossGuids[1] -cne 'd60cb515fd584a789f37642c28f0c8d5') {
    throw 'Exact BossFinalBullet_Gunon GUID required as the second target.'
}
$outFull = [IO.Path]::GetFullPath($Out)
$buildRoot = [IO.Path]::GetFullPath((Join-Path $root 'build'))
if (-not $outFull.StartsWith($buildRoot + '\', [StringComparison]::OrdinalIgnoreCase) -or $outFull -eq $buildRoot) {
    throw 'Out must be a child of repository build/.'
}
if (Test-Path -LiteralPath $outFull) { throw 'Out must be fresh; no silent rerun.' }
$driver = Join-Path $PSScriptRoot 'RealPlayBossPresentationBulletPast.cs'
# run.ps1 默认游戏目录会落到 worktree 父目录（缺 UnityPlayer.dll），必须显式传。
$gameDirectory = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon'
if (-not (Test-Path -LiteralPath (Join-Path $gameDirectory 'UnityPlayer.dll'))) { throw 'GAME_DIRECTORY_INCOMPLETE' }
$env:ETGM_BOSS_PRESENTATION_OBSERVE_ONLY = '0'
$arguments = [ordered]@{
    ProductPath = [IO.Path]::GetFullPath($ProductPath)
    OutputDirectory = $outFull
    GameDirectory = $gameDirectory
    BossRoomEntry = 'boss-presentation-bullet-past-room'
    ProgressionStartFloor = 1
    BossRoomTargetFloor = 1
    BossRoomBudget = $Seconds
    BossRoomMode = 'native'
    BossPresentationFixtureSource = $driver
    BossPresentationFixtureId = 'boss-presentation-bullet-past-room'
    BossPresentationFixtureIssue = 622
    BossPresentationFixtureBossGuid = $config.bossGuid
    BossPresentationFixtureTargetFloor = 0
    BossPresentationFixtureRoomName = 'fs_bullet'
    BossPresentationFixtureObservationSeconds = [int]$config.observationSeconds
    # Bullet Past 后半段是 Agunim 死亡 → 王座房对白/门 → 地板断裂 → Bulletman ending
    # → 时间管制作人员名单 → 胜利页，hold 必须盖住整段。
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
    LaunchGame = -not [bool]$CompileOnly
    UserAuthorizedLive = $true
    SaveProtectionWaived = $true
    CompileOnly = [bool]$CompileOnly
}
& (Join-Path $root 'tests/run_real_play_probe.ps1') @arguments *>&1 | Tee-Object -FilePath ($outFull + '.trace.log')
if ($LASTEXITCODE -ne 0) { throw 'NATIVE_RUNNER_FAILED' }
Write-Output 'BULLET_PAST_STATUS INCOMPLETE(native-review-required)'
