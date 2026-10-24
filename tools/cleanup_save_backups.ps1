#requires -Version 7.0
# cleanup_save_backups.ps1 — 模板（由 prometheus 起草，待入库 tools/）
#
# 作用：清理 <Lane> 下所有 save-backup-*/ 副本目录里的文件，**保留**：
#   - 每一个 save-backup-*.manifest.json（逐文件 sha256 基线，删副本后比对仍可复现）
#   - 副本目录之外的任何文件（回执、日志、脚本、dry-run/apply 记录等）
# 执行方式：**只通过 tools/cleanup_gate.ps1**（默认干跑；-Apply 必须干跑 GATE=PASS 之后人工点头）
#
# 用法：
#   pwsh -NoProfile -File tools/cleanup_save_backups.ps1 -Lane build/lane-91-a1            # 干跑
#   pwsh -NoProfile -File tools/cleanup_save_backups.ps1 -Lane build/lane-91-a1 -Apply     # 真删（干跑 PASS 后）
#
# 设计要点：
#   1) -Expect 由脚本按「副本目录之外的每个文件」动态生成，绝不写死文件名；
#   2) 副本目录判定统一先把反斜杠换成正斜杠再匹配 ^(.*/)?save-backup-[^/]*/（Windows 路径踩过的坑）；
#   3) 若受保护文件数为 0，脚本直接 throw，不调门（防止门收到空期望）；
#   4) 门自身遇空期望会 ABORT，这里再兜一层。
param(
    [Parameter(Mandatory = $true)][string]$Lane,
    [switch]$Apply
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $Lane).Path
$gate = Join-Path $PSScriptRoot 'cleanup_gate.ps1'
if (-not (Test-Path -LiteralPath $gate -PathType Leaf)) {
    # after merging into tools/ the first probe wins; when run from build/templates/ fall back to the repo tools/ dir
    $candidates = @(
        (Join-Path $PSScriptRoot '..\tools\cleanup_gate.ps1'),
        (Join-Path $PSScriptRoot '..\..\tools\cleanup_gate.ps1')
    ) | ForEach-Object { [IO.Path]::GetFullPath($_) }
    $gate = @($candidates | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf }) | Select-Object -First 1
}
if (-not $gate -or -not (Test-Path -LiteralPath $gate -PathType Leaf)) { throw "cleanup_gate.ps1 not found (looked beside the script and in tools/)" }
$prefix = $root.TrimEnd('\') + '\'
$all = @(Get-ChildItem -LiteralPath $root -Recurse -File -Force)
$rows = foreach ($f in $all) {
    $rel = $f.FullName.Substring($prefix.Length) -replace '\\', '/'
    [pscustomobject]@{ rel = $rel; bytes = $f.Length; inBackup = ($rel -match '^(.*/)?save-backup-[^/]*/') }
}
$rows = @($rows)
$backupRows = @($rows | Where-Object { $_.inBackup })
$expect = @($rows | Where-Object { -not $_.inBackup } | ForEach-Object { $_.rel })
"LANE=$root"
"BACKUP_COPY_FILES=$($backupRows.Count) BACKUP_COPY_BYTES=$([long](($backupRows | Measure-Object bytes -Sum).Sum))"
"PROTECTED_FILES=$($expect.Count)"
if ($expect.Count -eq 0) { throw 'refusing to run: no protected file outside save-backup-*/ copies' }
if ($backupRows.Count -eq 0) { "NOTHING_TO_PRUNE=True"; exit 0 }
"GATE=$gate"
$gateArgs = @{ Out = $root; Expect = ($expect -join ',') }
if ($Apply) { $gateArgs.Apply = $true }
& $gate @gateArgs
exit $LASTEXITCODE
