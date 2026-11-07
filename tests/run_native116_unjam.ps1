# #116 T-unjam 原生双端窗口。
# 主机在 Ammoconda 上先走原生 BecomeBlackPhantom（名单 phantom=force），
# 驻留 1 秒后再走原生 UnbecomeBlackPhantom（名字 unjam=1），
# 客机侧读产品自己的 EtgmBossPart_* 视图 shader 是否在一个 0.5s tick 内还原。
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$Roster = 'roster-116-unjam.tsv'
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$env:ETGM_PROBE_ENEMY_ROSTER = Join-Path $root ('tests\fixtures\enemy-roster\' + $Roster)
$env:ETGM_PROBE_ENEMY_ROSTER_DWELL = '40'
& (Join-Path $root 'tests\run_real_play_probe.ps1') `
    -LaunchGame -UserAuthorizedLive -SaveProtectionWaived `
    -FloorProgression -ProgressionFloors 1 -ProgressionSeconds 240 -TimeoutSeconds 600 `
    -RoleCount 2 -Seed 892748981 -TeammateCapture off `
    -CameraView room `
    -ProductPath $ProductPath -OutputDirectory $OutputDirectory
exit $LASTEXITCODE
