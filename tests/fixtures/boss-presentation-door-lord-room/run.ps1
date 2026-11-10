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
if ($config.mode -ne 'native-elevator-direct-boss-room') { throw 'Native elevator transport required.' }
if ($config.bossGuid -cne '9189f46c47564ed588b9108965f975c9') { throw 'Exact BossDoorMimic GUID required.' }
$outFull = [IO.Path]::GetFullPath($Out)
$buildRoot = [IO.Path]::GetFullPath((Join-Path $root 'build'))
if (-not $outFull.StartsWith($buildRoot + '\', [StringComparison]::OrdinalIgnoreCase) -or $outFull -eq $buildRoot) {
    throw 'Out must be a child of repository build/.'
}
if (Test-Path -LiteralPath $outFull) { throw 'Out must be fresh; no silent rerun.' }
$driver = Join-Path $PSScriptRoot 'RealPlayBossPresentationDoorLord.cs'
$gameDirectory = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon'
if (-not (Test-Path -LiteralPath (Join-Path $gameDirectory 'UnityPlayer.dll'))) { throw 'GAME_DIRECTORY_INCOMPLETE' }
$env:ETGM_BOSS_PRESENTATION_OBSERVE_ONLY = '0'
# #617：BossDoorMimicRoom01 是 category=3(BOSS)/subCategoryBoss=0(FLOOR_BOSS)，
# 与 #610 那个 MINI_BOSS 房不同，pin 进 PriorFloorSelectedBossRoom 在结构上是同类房间。
# 它不在 BossFloorData 里（走 OverrideBosses 1/75 覆盖），故 SelectBossRoom 的
# placed-guid/name 解析会失败，回退到 ResolveByName 按名字取原型。
$arguments = [ordered]@{
    ProductPath = [IO.Path]::GetFullPath($ProductPath)
    OutputDirectory = $outFull
    GameDirectory = $gameDirectory
    BossRoomEntry = 'boss-presentation-door-lord-room'
    ProgressionStartFloor = 1
    BossRoomTargetFloor = [int]$config.targetFloor
    BossRoomBudget = $Seconds
    BossRoomMode = 'native'
    BossPresentationFixtureSource = $driver
    BossPresentationFixtureId = 'boss-presentation-door-lord-room'
    BossPresentationFixtureIssue = 617
    BossPresentationFixtureBossGuid = $config.bossGuid
    BossPresentationFixtureTargetFloor = [int]$config.targetFloor
    BossPresentationFixtureRoomName = $config.expectedRoom.name
    BossPresentationFixtureObservationSeconds = [int]$config.observationSeconds
    BossPresentationFixturePinBossRoom = $true
    # w1 用默认 4s hold，boss 在 32.8s 倒下、81.9s 就 teardown，观察协程被杀没写 verdict。
    # 给 blocker 封/解与收尾留出真实时间；与 observationSeconds 一起由 900s 窗口覆盖。
    BossPresentationFixturePostKillHoldSeconds = 120
    RoutePlan = (Join-Path $PSScriptRoot 'route.json')
    CameraView = 'room'
    RoleCount = 2
    FloorCount = 2
    FreshHost = $false
    DifferentCharacters = $true
    TimeoutSeconds = $TimeoutSeconds
    CompileOnly = [bool]$CompileOnly
}
if (-not $CompileOnly) {
    $arguments.LaunchGame = $true
    $arguments.UserAuthorizedLive = $true
    $arguments.SaveProtectionWaived = $true
}
& (Join-Path $root 'tests/run_real_play_probe.ps1') @arguments *>&1 | Tee-Object -FilePath ($outFull + '.trace.log')
if ($LASTEXITCODE -ne 0) { throw 'NATIVE_RUNNER_FAILED' }
Write-Output 'DOORLORD_STATUS INCOMPLETE(native-review-required)'
