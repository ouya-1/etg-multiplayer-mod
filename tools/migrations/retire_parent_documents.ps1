#requires -Version 7.0
[CmdletBinding()]
param([string]$ArchiveCommit = '')

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$game = Split-Path $project -Parent
$report = Join-Path $project 'local/gitea-migration-20261011'
$archive = 'docs/history/parent-snapshot-20261012'
$planPath = Join-Path $report 'parent-document-retirement-plan.json'
$sources = @(
    'README.md', '安装教程.txt', 'DUNGEON_AUTHORITY_FIX_2026-09-27.md',
    'STEAMNET_SOCKETS_2026-09-29.md', 'BUILD-INFO.txt', 'SHA256SUMS.txt',
    'SOURCE-SHA256SUMS.txt', 'COMPILE-INPUT-SHA256SUMS.txt',
    'docs/NPC-05_to_08_audit_2026-10-06.md', 'docs/NPC-05至08审计_2026-10-06.md',
    'multiplayer_mod/local/itemtips-plan.md', 'multiplayer_mod/local/post-batch-plan.md',
    'multiplayer_mod/local/test-gap-plan.md', 'multiplayer_mod/local/weaknet-verify-plan.md'
)
function Assert-SafeFile([string]$Path) {
    $full = [IO.Path]::GetFullPath($Path)
    if (-not $full.StartsWith($game + '\', [StringComparison]::OrdinalIgnoreCase) -or
        -not (Test-Path -LiteralPath $full -PathType Leaf)) { throw "Invalid file: $Path" }
    $current = $full
    while ($current -and $current.Length -ge $game.Length) {
        $item = Get-Item -LiteralPath $current
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point: $($item.FullName)" }
        $current = Split-Path $current -Parent
    }
}
function Write-NewJson([string]$Path, $Value) {
    $bytes = [Text.Encoding]::UTF8.GetBytes(($Value | ConvertTo-Json -Depth 12) + "`n")
    $stream = [IO.File]::Open($Path, [IO.FileMode]::CreateNew)
    try { $stream.Write($bytes, 0, $bytes.Length) } finally { $stream.Dispose() }
}
if (-not $ArchiveCommit) {
    if (Test-Path -LiteralPath $planPath) { throw 'The parent retirement plan already exists.' }
    $records = foreach ($relative in $sources) {
        $source = Join-Path $game $relative
        Assert-SafeFile $source
        $copyPath = "$archive/$relative"
        $destination = Join-Path $project $copyPath
        if (Test-Path -LiteralPath $destination) { throw "Archive path already exists: $destination" }
        [IO.Directory]::CreateDirectory((Split-Path $destination -Parent)) | Out-Null
        Copy-Item -LiteralPath $source -Destination $destination
        Assert-SafeFile $destination
        $hash = (Get-FileHash -LiteralPath $source).Hash
        if ((Get-FileHash -LiteralPath $destination).Hash -cne $hash) { throw "Archive copy mismatch: $source" }
        [ordered]@{
            original = $relative; archivePath = $copyPath
            bytes = (Get-Item -LiteralPath $source).Length; sha256 = $hash
            gitBlob = (git -C $project hash-object --no-filters -- $source).Trim()
        }
    }
    Write-NewJson $planPath ([ordered]@{ schema = 1; records = @($records) })
    Write-Output "PREPARED: $($records.Count) historical documents. Commit and push only $archive before retirement."
    exit 0
}

if ($ArchiveCommit -notmatch '^[a-f0-9]{40}$') { throw 'A full immutable archive commit is required.' }
git -C $project merge-base --is-ancestor $ArchiveCommit origin/main
if ($LASTEXITCODE -ne 0) { throw 'The archive commit has not been confirmed on origin/main.' }
$plan = Get-Content -LiteralPath $planPath -Raw | ConvertFrom-Json
if ($plan.schema -ne 1 -or (Compare-Object @($plan.records.original) $sources)) {
    throw 'The plan does not match the reviewed document list.'
}
foreach ($record in $plan.records) {
    $source = Join-Path $game $record.original
    $copy = Join-Path $project $record.archivePath
    Assert-SafeFile $source
    Assert-SafeFile $copy
    if ($record.archivePath -cne "$archive/$($record.original)" -or
        (Get-FileHash -LiteralPath $source).Hash -cne $record.sha256 -or
        (Get-FileHash -LiteralPath $copy).Hash -cne $record.sha256) { throw "Document changed: $source" }
    $blob = git -C $project rev-parse "${ArchiveCommit}:$($record.archivePath)"
    if ($LASTEXITCODE -ne 0 -or $blob.Trim() -cne $record.gitBlob) { throw "Git archive mismatch: $source" }
}
if (Get-Process -Name EtG -ErrorAction SilentlyContinue) { throw 'The game is running.' }
$manifestPath = Join-Path $project 'docs/history/parent-retirement.json'
if (Test-Path -LiteralPath $manifestPath) { throw 'Parent document retirement has already been recorded.' }
foreach ($record in $plan.records) {
    foreach ($path in @((Join-Path $game $record.original), (Join-Path $project $record.archivePath))) {
        Assert-SafeFile $path
        Remove-Item -LiteralPath $path
    }
}
Write-NewJson $manifestPath ([ordered]@{
    schema = 1; status = 'PASS'; retired = Get-Date -Format o; archiveCommit = $ArchiveCommit
    scope = '父游戏目录旧说明、旧发行清单、两份 NPC 报告及 local 四份旧计划；原件仅保留在 Git 历史中。'
    records = @($plan.records); parentReadmeAction = '替换为当前 Mod 项目入口'
})
Write-Output "PASS: retired $($plan.records.Count) documents and their temporary current-tree archive copies."
