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
if ($config.bossGuid -cne '39de9bd6a863451a97906d949c103538') { throw 'Exact Fusebomb GUID required.' }
$outFull = [IO.Path]::GetFullPath($Out)
$buildRoot = [IO.Path]::GetFullPath((Join-Path $root 'build'))
if (-not $outFull.StartsWith($buildRoot + '\', [StringComparison]::OrdinalIgnoreCase) -or $outFull -eq $buildRoot) {
    throw 'Out must be a child of repository build/.'
}
if (Test-Path -LiteralPath $outFull) { throw 'Out must be fresh; no silent rerun.' }
$driver = Join-Path $PSScriptRoot 'RealPlayBossPresentationFusebomb.cs'
$gameDirectory = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon'
if (-not (Test-Path -LiteralPath (Join-Path $gameDirectory 'UnityPlayer.dll'))) { throw 'GAME_DIRECTORY_INCOMPLETE' }
$env:ETGM_BOSS_PRESENTATION_OBSERVE_ONLY = '0'
$arguments = [ordered]@{
    ProductPath = [IO.Path]::GetFullPath($ProductPath)
    OutputDirectory = $outFull
    GameDirectory = $gameDirectory
    BossRoomEntry = 'boss-presentation-fusebomb-room'
    ProgressionStartFloor = 1
    BossRoomTargetFloor = [int]$config.targetFloor
    BossRoomBudget = $Seconds
    BossRoomMode = 'native'
    BossPresentationFixtureSource = $driver
    BossPresentationFixtureId = 'boss-presentation-fusebomb-room'
    BossPresentationFixtureIssue = 610
    BossPresentationFixtureBossGuid = $config.bossGuid
    BossPresentationFixtureTargetFloor = [int]$config.targetFloor
    BossPresentationFixtureRoomName = $config.expectedRoom.name
    BossPresentationFixtureObservationSeconds = [int]$config.observationSeconds
    # #610：FusebombRoom01 由注入条目的 overrideExactRoom 指定，不在 BossFloorData 里，
    # 现役 Resolve 抓不到；pin 走按名字取原型那条分支（tests/RealPlayBossRoomEntry.cs ResolveByName）。
    BossPresentationFixturePinBossRoom = $true
    RoutePlan = (Join-Path $PSScriptRoot 'route.json')
    CameraView = 'room'
    RoleCount = 2
    FloorCount = 2
    Seed = [int]$config.seed
    # 票面写明：主机 fresh 必须 `-FreshHost` 且不给 `-HostSaveDirectory`。
    FreshHost = $true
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
Write-Output 'FUSEBOOM_STATUS INCOMPLETE(native-review-required)'
