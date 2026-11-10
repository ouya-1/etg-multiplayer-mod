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
# #610 fuse1 原生窗（2026-11-10）证伪了 pin 入口：BossManager.SelectBossRoom() 无条件返回
# PriorFloorSelectedBossRoom，把 FusebombRoom01 顶进**每一层**的 boss 节点，Forge 生成连失败 33 次，
# 第 5 层 NativeFloorReady 恒假。而它本身是 MINI_BOSS 房（subCategoryBoss=1），本就不该进 boss 节点。
# 走通需要「自然生成 + 按名找 MINI_BOSS 房 + 走过去」，现有模板三处都表达不了。补齐前拒绝启动。
# 证据：docs/current/evidence-614-622/fusebomb-pin-refuted-20261110.md
throw 'BLOCKED(#610): pin entry refuted by native window; natural-generation MINI_BOSS path not implemented.'
# ↓ 以下启动装配在补齐 MINI_BOSS 自然入口之前不可达；保留原文以便那时直接改回来。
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
